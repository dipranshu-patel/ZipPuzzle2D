using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ZipPuzzle
{
    public class ZipBoard : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public const int MaxHintsPerLevel = 5;

        [Header("Scene & Prefab References")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Canvas parentCanvas;
        [SerializeField] private Transform boardShakeRoot;
        [SerializeField] private Transform boardTilesRoot;
        [SerializeField] private SpriteRenderer boardCardBackground;
        [SerializeField] private CellTile cellTilePrefab;
        [SerializeField] private AudioManager audioManager;

        [Header("Line Path & Gradients (3-4 presets)")]
        [SerializeField] private LineRenderer lineRenderer;
        [SerializeField] private SpriteRenderer startCapRenderer;
        [SerializeField] private SpriteRenderer tipCapRenderer;
        [SerializeField] private Gradient[] lineGradients;

        [Header("Sizing & Timing")]
        [Range(0.7f, 0.98f)][SerializeField] private float viewportFillRatio = 0.92f;
        [Range(0.02f, 0.16f)][SerializeField] private float cellGapRatio = 0.08f;
        [SerializeField] private float boardCardPaddingRatio = 0.35f;
        [SerializeField] private float victoryRedrawDuration = 1.5f;
        [SerializeField] private float shakeDuration = 0.22f;
        [SerializeField] private float shakeIntensity = 0.12f;

        private RectTransform activeViewportRect;
        private ZipLevel currentLevel;
        private CellTile[,] tileGrid;

        private readonly List<Vector2Int> currentPath = new List<Vector2Int>();
        private readonly List<Vector3> currentWorldPoints = new List<Vector3>();
        private readonly List<LineRenderer> segmentPool = new List<LineRenderer>();
        private readonly List<Gradient> segmentGradientPool = new List<Gradient>();
        private readonly List<SpriteRenderer> jointPool = new List<SpriteRenderer>();
        private SpriteRenderer movingVictoryCap;
        private readonly GradientColorKey[] tempColorKeys = new GradientColorKey[2];
        private readonly GradientAlphaKey[] tempAlphaKeys =
        {
            new GradientAlphaKey(1f, 0f),
            new GradientAlphaKey(1f, 1f)
        };

        private Gradient activeGradient;
        private int lastGradientIndex = -1;
        private int maxNumber;
        private Vector2Int startPos;
        private int nextExpectedNumber = 2;
        private int hintsRemaining = MaxHintsPerLevel;
        private float elapsedSeconds;

        private bool isLevelLoaded;
        private bool isDragging;
        private bool isInputLocked;
        private bool isTimerPaused;
        private bool isLevelComplete;

        private float cellStepSize = 1f;
        private Vector3 gridTopLeftCenter;
        private Vector3 boardShakeBaseLocalPos;
        private Vector2Int lastRejectedCell = new Vector2Int(-1, -1);
        private Coroutine shakeCoroutine;

        public event Action<int> OnHintsChanged;
        public event Action<float> OnTimerUpdated;
        public event Action<int, float> OnLevelCompleted;

        public float BoardWorldWidth => currentLevel != null ? currentLevel.Columns * cellStepSize : 5f;
        public float BoardWorldHeight => currentLevel != null ? currentLevel.Rows * cellStepSize : 5f;
        public Vector3 BoardWorldCenter => boardTilesRoot != null ? boardTilesRoot.position : Vector3.zero;

        private void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (parentCanvas == null) parentCanvas = GetComponentInParent<Canvas>();
            EnsureDefaultGradients();
            ConfigureLineRenderer();
            ClearLine();
        }

        private void Reset()
        {
            ResetDefaultGradients();
        }

        private void Update()
        {
            if (isLevelLoaded && !isLevelComplete && !isTimerPaused && !isInputLocked)
            {
                elapsedSeconds += Time.deltaTime;
                OnTimerUpdated?.Invoke(elapsedSeconds);
            }
        }

        [ContextMenu("Reset Default Gradients")]
        public void ResetDefaultGradients()
        {
            lineGradients = new[]
            {
                CreateGradient(new Color(0.49f, 0.83f, 0.99f), new Color(0.15f, 0.39f, 0.92f)), // Sky -> Royal Blue
                CreateGradient(new Color(0.37f, 0.92f, 0.83f), new Color(0.01f, 0.52f, 0.78f)), // Aqua Mint -> Ocean Blue
                CreateGradient(new Color(0.58f, 0.77f, 0.99f), new Color(0.39f, 0.40f, 0.95f)), // Ice Blue -> Indigo
                CreateGradient(new Color(0.40f, 0.91f, 0.98f), new Color(0.23f, 0.51f, 0.96f))  // Glacier Cyan -> Azure
            };
        }

        public void SetViewportRect(RectTransform viewportRect)
        {
            activeViewportRect = viewportRect;
            if (isLevelLoaded) RefitBoard();
        }

        public void SetPaused(bool paused)
        {
            isTimerPaused = paused;
            isInputLocked = paused || isLevelComplete;
        }

        public void SetBoardVisible(bool visible)
        {
            if (boardShakeRoot != null) boardShakeRoot.gameObject.SetActive(visible);
        }

        public void LoadLevel(ZipLevel level)
        {
            if (level == null) return;

            StopAllCoroutines();
            if (boardShakeRoot != null) boardShakeRoot.localPosition = Vector3.zero;

            currentLevel = level;
            if (!currentLevel.TryValidate(out maxNumber, out startPos, out _, out string error))
            {
                Debug.LogError($"Invalid Level {level.LevelNumber}: {error}");
                return;
            }

            isLevelLoaded = true;
            isLevelComplete = false;
            isInputLocked = false;
            isTimerPaused = false;
            isDragging = false;

            elapsedSeconds = 0f;
            hintsRemaining = MaxHintsPerLevel;
            nextExpectedNumber = 2;
            lastRejectedCell = new Vector2Int(-1, -1);

            currentPath.Clear();
            currentWorldPoints.Clear();

            SetBoardVisible(true);
            RebuildGridVisuals();
            RollRandomGradient();
            ClearLine();
            RefitBoard();

            OnHintsChanged?.Invoke(hintsRemaining);
            OnTimerUpdated?.Invoke(elapsedSeconds);
        }

        public void RestartLevel()
        {
            if (currentLevel != null) LoadLevel(currentLevel);
        }

        public void UndoStep()
        {
            if (!isLevelLoaded || isInputLocked || isLevelComplete || currentPath.Count == 0) return;
            PopLastCell();
            SyncLineVisuals();
        }

        public void UseHint()
        {
            if (!isLevelLoaded || isInputLocked || isLevelComplete || hintsRemaining <= 0) return;

            if (!ZipSolver.TryGetHintResult(currentLevel, currentPath, out List<Vector2Int> resultingPath))
            {
                TriggerShake();
                return;
            }

            hintsRemaining--;
            OnHintsChanged?.Invoke(hintsRemaining);
            ApplyPathState(resultingPath);
            audioManager?.PlayCellPaint();

            if (IsBoardSolved()) CompleteLevel();
        }

        public void RefitBoard()
        {
            if (!isLevelLoaded || currentLevel == null || targetCamera == null) return;
            if (!TryGetViewportWorldBounds(out Vector3 worldCenter, out float availWidth, out float availHeight)) return;

            if (boardShakeRoot != null)
            {
                boardShakeRoot.position = new Vector3(worldCenter.x, worldCenter.y, 0f);
                boardShakeBaseLocalPos = boardShakeRoot.localPosition;
            }
            if (boardTilesRoot != null) boardTilesRoot.position = new Vector3(worldCenter.x, worldCenter.y, 0f);

            float usableW = availWidth * viewportFillRatio;
            float usableH = availHeight * viewportFillRatio;
            cellStepSize = Mathf.Min(usableW / currentLevel.Columns, usableH / currentLevel.Rows);

            float tileVisualSize = cellStepSize * (1f - cellGapRatio);
            float totalW = currentLevel.Columns * cellStepSize;
            float totalH = currentLevel.Rows * cellStepSize;

            gridTopLeftCenter = new Vector3(
                worldCenter.x - totalW * 0.5f + cellStepSize * 0.5f,
                worldCenter.y + totalH * 0.5f - cellStepSize * 0.5f,
                0f
            );

            for (int y = 0; y < currentLevel.Rows; y++)
            {
                for (int x = 0; x < currentLevel.Columns; x++)
                {
                    CellTile tile = tileGrid[x, y];
                    if (tile == null) continue;
                    tile.transform.position = GridToWorld(x, y);
                    tile.Setup(x, y, currentLevel.GetNumber(x, y), tileVisualSize);
                }
            }

            for (int i = 0; i < currentPath.Count; i++)
            {
                Vector2Int c = currentPath[i];
                tileGrid[c.x, c.y].SetVisited(true);
            }

            if (boardCardBackground != null)
            {
                boardCardBackground.transform.position = new Vector3(worldCenter.x, worldCenter.y, 0f);
                boardCardBackground.sortingOrder = 0;
                float pad = cellStepSize * boardCardPaddingRatio;
                Vector2 cardSize = new Vector2(totalW + pad, totalH + pad);

                if (boardCardBackground.drawMode != SpriteDrawMode.Simple)
                {
                    boardCardBackground.size = cardSize;
                    boardCardBackground.transform.localScale = Vector3.one;
                }
                else if (boardCardBackground.sprite != null && boardCardBackground.sprite.bounds.size.x > 0.001f)
                {
                    Vector2 baseSize = boardCardBackground.sprite.bounds.size;
                    boardCardBackground.transform.localScale = new Vector3(cardSize.x / baseSize.x, cardSize.y / baseSize.y, 1f);
                }
            }

            UpdateLineWidth();
            SyncLineVisuals();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!isLevelLoaded || isInputLocked || isLevelComplete) return;
            lastRejectedCell = new Vector2Int(-1, -1);

            if (!TryScreenToGrid(eventData.position, out Vector2Int cell)) return;

            if (currentPath.Count == 0)
            {
                if (cell == startPos)
                {
                    PushCell(startPos);
                    SyncLineVisuals();
                    audioManager?.PlayCellPaint();
                    isDragging = true;
                }
                else if (currentLevel.GetNumber(cell) > 0)
                {
                    TriggerShake();
                }
                return;
            }

            int existingIdx = currentPath.IndexOf(cell);
            if (existingIdx >= 0)
            {
                RewindToIndex(existingIdx);
                SyncLineVisuals();
                isDragging = true;
                return;
            }

            isDragging = true;
            TryMovePointerToCell(cell);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!isDragging || !isLevelLoaded || isInputLocked || isLevelComplete || currentPath.Count == 0) return;
            if (!TryScreenToGrid(eventData.position, out Vector2Int targetCell)) return;
            TryMovePointerToCell(targetCell);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            isDragging = false;
            lastRejectedCell = new Vector2Int(-1, -1);
        }

        private void TryMovePointerToCell(Vector2Int targetCell)
        {
            Vector2Int tip = currentPath[currentPath.Count - 1];
            if (targetCell == tip)
            {
                lastRejectedCell = new Vector2Int(-1, -1);
                return;
            }

            if (currentPath.Count >= 2 && targetCell == currentPath[currentPath.Count - 2])
            {
                PopLastCell();
                SyncLineVisuals();
                lastRejectedCell = new Vector2Int(-1, -1);
                return;
            }

            int dx = targetCell.x - tip.x;
            int dy = targetCell.y - tip.y;
            int manhattan = Mathf.Abs(dx) + Mathf.Abs(dy);

            if (manhattan == 1)
            {
                TryStepForward(targetCell);
                return;
            }

            if ((dx == 0 || dy == 0) && manhattan <= 3)
            {
                int stepX = dx == 0 ? 0 : (dx > 0 ? 1 : -1);
                int stepY = dy == 0 ? 0 : (dy > 0 ? 1 : -1);
                Vector2Int stepPos = tip;

                for (int i = 0; i < manhattan; i++)
                {
                    stepPos = new Vector2Int(stepPos.x + stepX, stepPos.y + stepY);
                    if (currentPath.Count >= 2 && stepPos == currentPath[currentPath.Count - 2])
                    {
                        PopLastCell();
                        SyncLineVisuals();
                        continue;
                    }

                    if (!TryStepForward(stepPos) || isLevelComplete) break;
                }
            }
        }

        private bool TryStepForward(Vector2Int nextCell)
        {
            if (currentPath.Contains(nextCell)) return false;

            if (nextExpectedNumber > maxNumber)
            {
                if (lastRejectedCell != nextCell)
                {
                    lastRejectedCell = nextCell;
                    TriggerShake();
                }
                return false;
            }

            int num = currentLevel.GetNumber(nextCell);
            if (num == 0)
            {
                PushCell(nextCell);
                SyncLineVisuals();
                audioManager?.PlayCellPaint();
                lastRejectedCell = new Vector2Int(-1, -1);
                return true;
            }

            if (num != nextExpectedNumber)
            {
                if (lastRejectedCell != nextCell)
                {
                    lastRejectedCell = nextCell;
                    TriggerShake();
                }
                return false;
            }

            if (num == maxNumber)
            {
                PushCell(nextCell);
                SyncLineVisuals();
                audioManager?.PlayCellPaint();

                if (currentPath.Count == currentLevel.TotalCells)
                {
                    CompleteLevel();
                    return true;
                }

                lastRejectedCell = nextCell;
                TriggerShake();
                FlashLeftoverCells(nextCell);
                return false;
            }

            PushCell(nextCell);
            SyncLineVisuals();
            audioManager?.PlayCellPaint();
            lastRejectedCell = new Vector2Int(-1, -1);
            return true;
        }

        private void PushCell(Vector2Int cell)
        {
            currentPath.Add(cell);
            tileGrid[cell.x, cell.y].SetVisited(true);
            tileGrid[cell.x, cell.y].ClearFlash();

            int num = currentLevel.GetNumber(cell);
            if (num > 0 && num == nextExpectedNumber) nextExpectedNumber++;
            else if (num == 1 && currentPath.Count == 1) nextExpectedNumber = 2;
        }

        private void PopLastCell()
        {
            if (currentPath.Count == 0) return;

            int lastIdx = currentPath.Count - 1;
            Vector2Int removed = currentPath[lastIdx];
            currentPath.RemoveAt(lastIdx);
            tileGrid[removed.x, removed.y].SetVisited(false);

            int num = currentLevel.GetNumber(removed);
            if (num == 1) nextExpectedNumber = 2;
            else if (num > 1) nextExpectedNumber = num;
        }

        private void RewindToIndex(int targetIndex)
        {
            while (currentPath.Count - 1 > targetIndex) PopLastCell();
        }

        private void ApplyPathState(IReadOnlyList<Vector2Int> newPath)
        {
            currentPath.Clear();
            for (int y = 0; y < currentLevel.Rows; y++)
            {
                for (int x = 0; x < currentLevel.Columns; x++)
                {
                    tileGrid[x, y].SetVisited(false);
                    tileGrid[x, y].ClearFlash();
                }
            }

            nextExpectedNumber = 2;
            for (int i = 0; i < newPath.Count; i++) PushCell(newPath[i]);
            SyncLineVisuals();
        }

        private bool IsBoardSolved()
        {
            if (currentLevel == null || currentPath.Count != currentLevel.TotalCells) return false;
            return currentLevel.GetNumber(currentPath[currentPath.Count - 1]) == maxNumber && nextExpectedNumber > maxNumber;
        }

        private void CompleteLevel()
        {
            isLevelComplete = true;
            isInputLocked = true;
            isDragging = false;
            audioManager?.PlayLevelComplete();
            StartCoroutine(VictoryRoutine());
        }

        private IEnumerator VictoryRoutine()
        {
            SyncLineVisuals();
            yield return AnimateVictoryRedraw(currentWorldPoints, victoryRedrawDuration);
            OnLevelCompleted?.Invoke(currentLevel.LevelNumber, elapsedSeconds);
        }

        private void FlashLeftoverCells(Vector2Int finalCellToExclude)
        {
            for (int y = 0; y < currentLevel.Rows; y++)
            {
                for (int x = 0; x < currentLevel.Columns; x++)
                {
                    Vector2Int pos = new Vector2Int(x, y);
                    if (pos == finalCellToExclude || currentPath.Contains(pos)) continue;
                    tileGrid[x, y].FlashRedOnce(1f);
                }
            }
        }

        private void TriggerShake()
        {
            if (boardShakeRoot == null) return;
            if (shakeCoroutine != null) StopCoroutine(shakeCoroutine);
            shakeCoroutine = StartCoroutine(ShakeRoutine());
        }

        private IEnumerator ShakeRoutine()
        {
            float elapsed = 0f;

            while (elapsed < shakeDuration)
            {
                elapsed += Time.deltaTime;
                float damper = 1f - Mathf.Clamp01(elapsed / shakeDuration);
                float offsetX = Mathf.Sin(elapsed * 55f) * shakeIntensity * damper;
                float offsetY = Mathf.Cos(elapsed * 45f) * shakeIntensity * 0.4f * damper;
                boardShakeRoot.localPosition = boardShakeBaseLocalPos + new Vector3(offsetX, offsetY, 0f);
                yield return null;
            }

            boardShakeRoot.localPosition = boardShakeBaseLocalPos;
            shakeCoroutine = null;
        }

        private void RebuildGridVisuals()
        {
            if (boardTilesRoot == null || cellTilePrefab == null)
            {
                Debug.LogError("ZipBoard is missing BoardTilesRoot or CellTilePrefab in the Inspector!");
                return;
            }
            for (int i = boardTilesRoot.childCount - 1; i >= 0; i--) Destroy(boardTilesRoot.GetChild(i).gameObject);

            tileGrid = new CellTile[currentLevel.Columns, currentLevel.Rows];
            for (int y = 0; y < currentLevel.Rows; y++)
            {
                for (int x = 0; x < currentLevel.Columns; x++)
                {
                    CellTile tile = Instantiate(cellTilePrefab, boardTilesRoot);
                    tile.name = $"Cell_{x}_{y}";
                    tileGrid[x, y] = tile;
                }
            }
        }

        private void SyncLineVisuals()
        {
            currentWorldPoints.Clear();
            for (int i = 0; i < currentPath.Count; i++)
            {
                Vector2Int cell = currentPath[i];
                currentWorldPoints.Add(GridToWorld(cell.x, cell.y));
            }
            UpdateLine(currentWorldPoints);
        }

        private void EnsureDefaultGradients()
        {
            if (lineGradients == null || lineGradients.Length == 0) ResetDefaultGradients();
        }

        private void ConfigureLineRenderer()
        {
            if (lineRenderer == null) return;
            lineRenderer.positionCount = 0;
            lineRenderer.enabled = false;
            HideCap(startCapRenderer);
            HideCap(tipCapRenderer);
        }

        private void RollRandomGradient()
        {
            EnsureDefaultGradients();
            int count = lineGradients.Length;
            int chosen = count == 1 ? 0 : UnityEngine.Random.Range(0, count);
            if (count > 1 && chosen == lastGradientIndex)
            {
                chosen = (chosen + UnityEngine.Random.Range(1, count)) % count;
            }

            lastGradientIndex = chosen;
            activeGradient = lineGradients[chosen];
            if (lineRenderer != null) lineRenderer.colorGradient = activeGradient;
        }

        private void UpdateLineWidth()
        {
            float lineWidth = cellStepSize * 0.64f;
            for (int i = 0; i < segmentPool.Count; i++)
            {
                if (segmentPool[i] != null) segmentPool[i].widthMultiplier = lineWidth;
            }
            for (int i = 0; i < jointPool.Count; i++)
            {
                ScaleCap(jointPool[i], lineWidth * 1.005f);
            }
            ScaleCap(movingVictoryCap, lineWidth * 1.005f);
        }

        private void UpdateLine(IReadOnlyList<Vector3> worldPoints)
        {
            if (worldPoints == null || worldPoints.Count == 0)
            {
                ClearLine();
                return;
            }

            float lineWidth = cellStepSize * 0.64f;
            int pointCount = worldPoints.Count;
            int segCount = pointCount - 1;
            EnsurePathPoolSize(segCount, pointCount);

            float denom = Mathf.Max(1, segCount);
            for (int i = 0; i < jointPool.Count; i++)
            {
                if (i < pointCount)
                {
                    Color jointCol = EvaluateActiveGradient(i / denom);
                    ScaleCap(jointPool[i], lineWidth * 1.005f);
                    ShowCap(jointPool[i], ToLocalLinePoint(worldPoints[i]), jointCol);
                }
                else
                {
                    HideCap(jointPool[i]);
                }
            }

            for (int i = 0; i < segmentPool.Count; i++)
            {
                LineRenderer seg = segmentPool[i];
                if (i < segCount)
                {
                    seg.gameObject.SetActive(true);
                    seg.widthMultiplier = lineWidth;
                    seg.positionCount = 2;
                    seg.SetPosition(0, ToLocalLinePoint(worldPoints[i]));
                    seg.SetPosition(1, ToLocalLinePoint(worldPoints[i + 1]));

                    Color c0 = EvaluateActiveGradient(i / denom);
                    Color c1 = EvaluateActiveGradient((i + 1) / denom);
                    ApplySegmentGradient(i, c0, c1);
                }
                else
                {
                    seg.gameObject.SetActive(false);
                }
            }

            HideCap(movingVictoryCap);
            HideCap(startCapRenderer);
            HideCap(tipCapRenderer);
        }

        private void ClearLine()
        {
            for (int i = 0; i < segmentPool.Count; i++)
            {
                if (segmentPool[i] != null) segmentPool[i].gameObject.SetActive(false);
            }
            for (int i = 0; i < jointPool.Count; i++)
            {
                HideCap(jointPool[i]);
            }
            HideCap(movingVictoryCap);
            HideCap(startCapRenderer);
            HideCap(tipCapRenderer);
        }

        private IEnumerator AnimateVictoryRedraw(IReadOnlyList<Vector3> fullWorldPoints, float duration)
        {
            ClearLine();
            if (fullWorldPoints == null || fullWorldPoints.Count < 2) yield break;

            int pointCount = fullWorldPoints.Count;
            int totalSegs = pointCount - 1;
            float lineWidth = cellStepSize * 0.64f;
            EnsurePathPoolSize(totalSegs, pointCount);

            float denom = totalSegs;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / duration);
                float exactSeg = progress * totalSegs;
                int activeSeg = Mathf.Min(totalSegs - 1, Mathf.FloorToInt(exactSeg));
                float segT = Mathf.Clamp01(exactSeg - activeSeg);

                for (int i = 0; i <= activeSeg; i++)
                {
                    ScaleCap(jointPool[i], lineWidth * 1.005f);
                    ShowCap(jointPool[i], ToLocalLinePoint(fullWorldPoints[i]), EvaluateActiveGradient(i / denom));

                    LineRenderer seg = segmentPool[i];
                    seg.gameObject.SetActive(true);
                    seg.widthMultiplier = lineWidth;
                    seg.positionCount = 2;

                    Vector3 startLocal = ToLocalLinePoint(fullWorldPoints[i]);
                    Vector3 endWorld = i < activeSeg
                        ? fullWorldPoints[i + 1]
                        : Vector3.Lerp(fullWorldPoints[i], fullWorldPoints[i + 1], segT);
                    seg.SetPosition(0, startLocal);
                    seg.SetPosition(1, ToLocalLinePoint(endWorld));

                    float tEnd = i < activeSeg ? (i + 1) / denom : Mathf.Lerp(i / denom, (i + 1) / denom, segT);
                    ApplySegmentGradient(i, EvaluateActiveGradient(i / denom), EvaluateActiveGradient(tEnd));
                }

                Vector3 movingTipWorld = Vector3.Lerp(fullWorldPoints[activeSeg], fullWorldPoints[activeSeg + 1], segT);
                ScaleCap(movingVictoryCap, lineWidth * 1.005f);
                ShowCap(movingVictoryCap, ToLocalLinePoint(movingTipWorld), EvaluateActiveGradient(progress));

                yield return null;
            }

            UpdateLine(fullWorldPoints);
        }

        private void EnsurePathPoolSize(int requiredSegments, int requiredJoints)
        {
            Transform lineParent = lineRenderer != null ? lineRenderer.transform : boardShakeRoot;
            Material lineMat = lineRenderer != null && lineRenderer.sharedMaterial != null
                ? lineRenderer.sharedMaterial
                : new Material(Shader.Find("Sprites/Default"));
            Sprite capSprite = startCapRenderer != null ? startCapRenderer.sprite : (tipCapRenderer != null ? tipCapRenderer.sprite : null);

            while (segmentPool.Count < requiredSegments)
            {
                GameObject segObj = new GameObject($"PathSeg_{segmentPool.Count}", typeof(LineRenderer));
                segObj.transform.SetParent(lineParent, false);
                LineRenderer seg = segObj.GetComponent<LineRenderer>();
                seg.useWorldSpace = false;
                seg.alignment = LineAlignment.TransformZ;
                seg.textureMode = LineTextureMode.Stretch;
                seg.numCapVertices = 0;
                seg.numCornerVertices = 0;
                seg.sortingOrder = 3;
                seg.sharedMaterial = lineMat;
                segObj.SetActive(false);

                segmentPool.Add(seg);
                segmentGradientPool.Add(new Gradient());
            }

            while (jointPool.Count < requiredJoints)
            {
                GameObject jointObj = new GameObject($"PathJoint_{jointPool.Count}", typeof(SpriteRenderer));
                jointObj.transform.SetParent(lineParent, false);
                SpriteRenderer sr = jointObj.GetComponent<SpriteRenderer>();
                sr.sprite = capSprite;
                sr.sortingOrder = 3;
                sr.enabled = false;
                jointPool.Add(sr);
            }

            if (movingVictoryCap == null)
            {
                GameObject tipObj = new GameObject("VictoryMovingTip", typeof(SpriteRenderer));
                tipObj.transform.SetParent(lineParent, false);
                movingVictoryCap = tipObj.GetComponent<SpriteRenderer>();
                movingVictoryCap.sprite = capSprite;
                movingVictoryCap.sortingOrder = 3;
                movingVictoryCap.enabled = false;
            }
        }

        private Color EvaluateActiveGradient(float t)
        {
            if (activeGradient != null) return activeGradient.Evaluate(t);
            return Color.Lerp(Color.cyan, Color.blue, t);
        }

        private void ApplySegmentGradient(int segIndex, Color startColor, Color endColor)
        {
            Gradient g = segmentGradientPool[segIndex];
            tempColorKeys[0] = new GradientColorKey(startColor, 0f);
            tempColorKeys[1] = new GradientColorKey(endColor, 1f);
            g.SetKeys(tempColorKeys, tempAlphaKeys);
            segmentPool[segIndex].colorGradient = g;
        }

        private Vector3 ToLocalLinePoint(Vector3 worldPos) =>
            lineRenderer != null ? lineRenderer.transform.InverseTransformPoint(worldPos) : worldPos;

        private Vector3 GridToWorld(int x, int y) =>
            new Vector3(gridTopLeftCenter.x + x * cellStepSize, gridTopLeftCenter.y - y * cellStepSize, 0f);

        private bool TryScreenToGrid(Vector2 screenPosition, out Vector2Int gridPos)
        {
            gridPos = default;
            if (!isLevelLoaded || targetCamera == null || cellStepSize <= 0.001f) return false;

            float camDist = Mathf.Abs(targetCamera.transform.position.z);
            Vector3 world = targetCamera.ScreenToWorldPoint(new Vector3(screenPosition.x, screenPosition.y, camDist));
            float leftEdge = gridTopLeftCenter.x - cellStepSize * 0.5f;
            float topEdge = gridTopLeftCenter.y + cellStepSize * 0.5f;

            int gx = Mathf.FloorToInt((world.x - leftEdge) / cellStepSize);
            int gy = Mathf.FloorToInt((topEdge - world.y) / cellStepSize);
            if (!currentLevel.InBounds(gx, gy)) return false;

            gridPos = new Vector2Int(gx, gy);
            return true;
        }

        private bool TryGetViewportWorldBounds(out Vector3 center, out float width, out float height)
        {
            center = Vector3.zero;
            width = 8f;
            height = 8f;
            if (targetCamera == null) return false;

            if (activeViewportRect == null)
            {
                height = targetCamera.orthographicSize * 1.2f;
                width = targetCamera.orthographicSize * 2f * targetCamera.aspect * 0.8f;
                return true;
            }

            Canvas.ForceUpdateCanvases();
            Vector3[] corners = new Vector3[4];
            activeViewportRect.GetWorldCorners(corners);

            Vector3 minW, maxW;
            if (parentCanvas != null && parentCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                float camDist = Mathf.Abs(targetCamera.transform.position.z);
                minW = targetCamera.ScreenToWorldPoint(new Vector3(corners[0].x, corners[0].y, camDist));
                maxW = targetCamera.ScreenToWorldPoint(new Vector3(corners[2].x, corners[2].y, camDist));
            }
            else
            {
                minW = corners[0];
                maxW = corners[2];
            }

            width = Mathf.Abs(maxW.x - minW.x);
            height = Mathf.Abs(maxW.y - minW.y);
            center = (minW + maxW) * 0.5f;

            if (width <= 0.05f || height <= 0.05f)
            {
                Debug.LogWarning($"Board viewport '{activeViewportRect.name}' has zero size (set Anchors to Stretch-All!). Using camera bounds fallback.");
                height = targetCamera.orthographicSize * 1.2f;
                width = targetCamera.orthographicSize * 2f * targetCamera.aspect * 0.8f;
                center = Vector3.zero;
            }
            return true;
        }

        private static Gradient CreateGradient(Color start, Color end)
        {
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
            );
            return g;
        }

        private static void ScaleCap(SpriteRenderer cap, float diameter)
        {
            if (cap == null || cap.sprite == null || cap.sprite.bounds.size.x <= 0.001f) return;
            float s = diameter / cap.sprite.bounds.size.x;
            cap.transform.localScale = new Vector3(s, s, 1f);
        }

        private static void ShowCap(SpriteRenderer cap, Vector3 localPos, Color color)
        {
            if (cap == null) return;
            cap.enabled = true;
            cap.sortingOrder = 3;
            cap.color = color;
            cap.transform.localPosition = localPos;
        }

        private static void HideCap(SpriteRenderer cap)
        {
            if (cap != null) cap.enabled = false;
        }
    }
}
