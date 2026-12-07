using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ZipPuzzle
{
    public class ZipGameUI : MonoBehaviour
    {
        [Header("Levels Data & Board")]
        [SerializeField] private TextAsset levelsTextFile;
        [SerializeField] private ZipBoard zipBoard;
        [SerializeField] private CanvasScaler canvasScaler;

        [Header("Panels")]
        [SerializeField] private GameObject levelSelectPanel;
        [SerializeField] private GameObject gameplayPanel;
        [SerializeField] private GameObject howToPlayPopup;
        [SerializeField] private GameObject solvedPopup;

        [Header("Level Select Grid (Light Blue Theme)")]
        [SerializeField] private GridLayoutGroup levelSelectGrid;
        [SerializeField] private Button levelCardPrefab;
        [SerializeField] private Sprite checkmarkSprite;
        [SerializeField] private Sprite playSprite;
        [SerializeField] private Sprite lockSprite;

        [Header("Gameplay HUD")]
        [SerializeField] private Button closeToMenuButton;
        [SerializeField] private TMP_Text levelTitleText;
        [SerializeField] private TMP_Text timerText;
        [SerializeField] private Image[] hintBulbIcons = new Image[5];
        [SerializeField] private Button howToPlayButton;
        [SerializeField] private Button undoButton;
        [SerializeField] private Button hintButton;
        [SerializeField] private Button restartButton;

        [Header("Responsive Portrait / Landscape Slots")]
        [SerializeField] private RectTransform statusRowRect;
        [SerializeField] private RectTransform howToPlayBtnRect;
        [SerializeField] private RectTransform bottomButtonsRect;
        [SerializeField] private RectTransform portraitBoardViewport;
        [SerializeField] private RectTransform portraitStatusSlot;
        [SerializeField] private RectTransform portraitFooterSlot;
        [SerializeField] private GameObject landscapeSidePanel;
        [SerializeField] private RectTransform landscapeBoardViewport;
        [SerializeField] private RectTransform landscapeSideControlsSlot;

        [Header("How to Play Popup (3x3 Animated Example)")]
        [SerializeField] private Button howToPlayBackdropButton;
        [SerializeField] private Button howToPlayCloseButton;
        [SerializeField] private Button howToPlayReplayButton;
        [SerializeField] private RectTransform[] miniCellCenters = new RectTransform[9];
        [SerializeField] private RectTransform miniPathContainer;
        [SerializeField] private Sprite squareSprite;
        [SerializeField] private Sprite circleSprite;

        [Header("Solved! Screen")]
        [SerializeField] private TMP_Text solvedLevelText;
        [SerializeField] private TMP_Text solvedTimeText;
        [SerializeField] private RawImage solvedPreviewImage;
        [SerializeField] private Button solvedReplayButton;
        [SerializeField] private Button solvedPlayNextButton;
        [SerializeField] private TMP_Text solvedPlayNextLabel;
        [SerializeField] private Camera previewCamera;
        [SerializeField] private RenderTexture previewRenderTexture;

        private static readonly Color CompletedBg = new Color(0.357f, 0.710f, 0.961f, 1f);
        private static readonly Color CompletedBevel = new Color(0.243f, 0.600f, 0.863f, 1f);
        private static readonly Color LockedBg = new Color(0.443f, 0.478f, 0.522f, 1f);
        private static readonly Color LockedBevel = new Color(0.341f, 0.373f, 0.412f, 1f);
        private static readonly Color ActiveBulb = Color.white;
        private static readonly Color SpentBulb = new Color(0.55f, 0.55f, 0.55f, 0.25f);

        private static readonly int[] TutorialSPath = { 0, 1, 2, 5, 4, 3, 6, 7, 8 };

        private List<ZipLevel> levels = new List<ZipLevel>();
        private readonly List<Button> spawnedCards = new List<Button>();
        private readonly List<Image> tutorialSegs = new List<Image>();
        private readonly List<Image> tutorialJoints = new List<Image>();
        private Image tutorialTip;
        private Coroutine tutorialCoroutine;

        private int activeLevelNumber = 1;
        private int lastScreenW = -1;
        private int lastScreenH = -1;

        private void Awake()
        {
            if (levelsTextFile != null) levels = ZipSolver.ParseLevels(levelsTextFile.text);

            if (zipBoard != null)
            {
                zipBoard.OnHintsChanged += UpdateHintsUI;
                zipBoard.OnTimerUpdated += UpdateTimerUI;
                zipBoard.OnLevelCompleted += HandleLevelCompleted;
            }

            if (closeToMenuButton != null) closeToMenuButton.onClick.AddListener(ShowLevelSelect);
            if (howToPlayButton != null) howToPlayButton.onClick.AddListener(OpenHowToPlay);
            if (undoButton != null) undoButton.onClick.AddListener(() => zipBoard?.UndoStep());
            if (hintButton != null) hintButton.onClick.AddListener(() => zipBoard?.UseHint());
            if (restartButton != null) restartButton.onClick.AddListener(() => zipBoard?.RestartLevel());

            if (howToPlayBackdropButton != null) howToPlayBackdropButton.onClick.AddListener(CloseHowToPlay);
            if (howToPlayCloseButton != null) howToPlayCloseButton.onClick.AddListener(CloseHowToPlay);
            if (howToPlayReplayButton != null) howToPlayReplayButton.onClick.AddListener(PlayTutorialAnimation);

            if (solvedReplayButton != null) solvedReplayButton.onClick.AddListener(HandleSolvedReplay);
            if (solvedPlayNextButton != null) solvedPlayNextButton.onClick.AddListener(HandleSolvedPlayNext);

            if (previewCamera != null) previewCamera.gameObject.SetActive(false);
        }

        private void Start()
        {
            SaveManager.SyncProgressWithLevelCount(levels.Count);
            BuildLevelCards();
            if (levelSelectPanel != null) ShowLevelSelect();
            else StartLevel(1);
        }

        private void Update()
        {
            if (Screen.width != lastScreenW || Screen.height != lastScreenH)
            {
                ApplyResponsiveLayout();
            }
        }

        [ContextMenu("Verify All Levels in levels.txt")]
        public void VerifyAllLevelsInTextAsset()
        {
            if (levelsTextFile == null)
            {
                Debug.LogWarning("Assign levelsTextFile in the Inspector first.");
                return;
            }

            List<ZipLevel> parsed = ZipSolver.ParseLevels(levelsTextFile.text);
            int solvableCount = 0;

            for (int i = 0; i < parsed.Count; i++)
            {
                ZipLevel lvl = parsed[i];
                if (!lvl.TryValidate(out _, out _, out _, out string err))
                {
                    Debug.LogError($"Level {lvl.LevelNumber} invalid: {err}");
                }
                else if (!ZipSolver.TrySolve(lvl, out _))
                {
                    Debug.LogError($"Level {lvl.LevelNumber} ({lvl.Rows}x{lvl.Columns}) is UNSOLVABLE!");
                }
                else
                {
                    solvableCount++;
                }
            }

            Debug.Log($"Zip Levels Verified: {solvableCount} / {parsed.Count} solvable.");
        }

        [ContextMenu("Reset Save Progress")]
        public void ResetSaveProgressMenu()
        {
            SaveManager.ResetProgress(Mathf.Max(50, levels.Count));
            RefreshLevelCards();
            Debug.Log("Save progress reset to Level 1.");
        }

        public void ShowLevelSelect()
        {
            if (howToPlayPopup != null) howToPlayPopup.SetActive(false);
            if (solvedPopup != null) solvedPopup.SetActive(false);
            if (gameplayPanel != null) gameplayPanel.SetActive(false);
            if (levelSelectPanel != null) levelSelectPanel.SetActive(true);

            zipBoard?.SetPaused(true);
            zipBoard?.SetBoardVisible(false);
            RefreshLevelCards();
            ApplyResponsiveLayout();
        }

        public void StartLevel(int levelNumber)
        {
            int idx = levelNumber - 1;
            if (idx < 0 || idx >= levels.Count) return;

            activeLevelNumber = levelNumber;
            if (levelSelectPanel != null) levelSelectPanel.SetActive(false);
            if (howToPlayPopup != null) howToPlayPopup.SetActive(false);
            if (solvedPopup != null) solvedPopup.SetActive(false);
            if (gameplayPanel != null) gameplayPanel.SetActive(true);

            if (levelTitleText != null) levelTitleText.text = $"Level {levelNumber}";
            ApplyResponsiveLayout();
            zipBoard?.LoadLevel(levels[idx]);
        }

        private void BuildLevelCards()
        {
            if (levelSelectGrid == null || levelCardPrefab == null) return;
            Transform container = levelSelectGrid.transform;

            for (int i = container.childCount - 1; i >= 0; i--) Destroy(container.GetChild(i).gameObject);
            spawnedCards.Clear();

            for (int i = 0; i < levels.Count; i++)
            {
                int levelNum = i + 1;
                Button cardBtn = Instantiate(levelCardPrefab, container);
                cardBtn.name = $"LV_{levelNum:00}";
                cardBtn.onClick.AddListener(() => StartLevel(levelNum));
                spawnedCards.Add(cardBtn);
            }
        }

        private void RefreshLevelCards()
        {
            for (int i = 0; i < spawnedCards.Count; i++)
            {
                int levelNum = i + 1;
                Button btn = spawnedCards[i];
                bool completed = SaveManager.IsLevelCompleted(levelNum);
                bool unlocked = SaveManager.IsLevelUnlocked(levelNum);

                Image face = btn.transform.Find("Face")?.GetComponent<Image>();
                Image bg = face != null ? face : btn.GetComponent<Image>();
                Image border = face != null ? btn.GetComponent<Image>() : btn.transform.Find("Border")?.GetComponent<Image>();
                Image icon = btn.transform.Find("Icon")?.GetComponent<Image>();
                TMP_Text label = btn.GetComponentInChildren<TMP_Text>(true);

                if (label != null) label.text = $"LV {levelNum}";

                if (completed)
                {
                    if (bg != null) bg.color = CompletedBg;
                    if (border != null) border.color = CompletedBevel;
                    if (icon != null) { icon.sprite = checkmarkSprite; icon.color = Color.white; icon.enabled = checkmarkSprite != null; }
                    if (label != null) label.color = Color.white;
                    btn.interactable = true;
                }
                else if (unlocked)
                {
                    if (bg != null) bg.color = Color.white;
                    if (border != null) border.color = CompletedBg;
                    if (icon != null) { icon.sprite = playSprite; icon.color = CompletedBg; icon.enabled = playSprite != null; }
                    if (label != null) label.color = CompletedBevel;
                    btn.interactable = true;
                }
                else
                {
                    if (bg != null) bg.color = LockedBg;
                    if (border != null) border.color = LockedBevel;
                    if (icon != null) { icon.sprite = lockSprite; icon.color = Color.white; icon.enabled = lockSprite != null; }
                    if (label != null) label.color = Color.white;
                    btn.interactable = false;
                }
            }
        }

        private void UpdateTimerUI(float seconds)
        {
            if (timerText == null) return;
            int total = Mathf.FloorToInt(Mathf.Max(0f, seconds));
            timerText.text = $"{total / 60:00}:{total % 60:00}";
        }

        private void UpdateHintsUI(int hintsRemaining)
        {
            if (hintBulbIcons != null)
            {
                for (int i = 0; i < hintBulbIcons.Length; i++)
                {
                    if (hintBulbIcons[i] != null)
                    {
                        hintBulbIcons[i].color = i < hintsRemaining ? ActiveBulb : SpentBulb;
                    }
                }
            }

            if (hintButton != null) hintButton.interactable = hintsRemaining > 0;
        }

        private void HandleLevelCompleted(int levelNumber, float finishSeconds)
        {
            SaveManager.MarkLevelCompleted(levelNumber, levels.Count);
            StartCoroutine(CaptureAndShowSolved(levelNumber, finishSeconds, levelNumber < levels.Count));
        }

        private IEnumerator CaptureAndShowSolved(int levelNumber, float finishSeconds, bool hasNext)
        {
            Texture previewTex = null;

            if (previewCamera != null && previewRenderTexture != null && zipBoard != null)
            {
                Vector3 center = zipBoard.BoardWorldCenter;
                float halfMax = Mathf.Max(zipBoard.BoardWorldWidth, zipBoard.BoardWorldHeight) * 0.56f;

                previewCamera.transform.position = new Vector3(center.x, center.y, -10f);
                previewCamera.orthographic = true;
                previewCamera.orthographicSize = halfMax;
                previewCamera.clearFlags = CameraClearFlags.SolidColor;
                previewCamera.backgroundColor = Color.white;
                previewCamera.cullingMask = 1 << 0;
                previewCamera.targetTexture = previewRenderTexture;

                previewCamera.gameObject.SetActive(true);
                yield return null;
                previewCamera.gameObject.SetActive(false);

                previewTex = previewRenderTexture;
            }

            if (solvedPopup == null)
            {
                if (activeLevelNumber < levels.Count) StartLevel(activeLevelNumber + 1);
                else RestartOrStayOnBoard();
                yield break;
            }

            if (gameplayPanel != null) gameplayPanel.SetActive(false);
            zipBoard?.SetBoardVisible(false);

            if (solvedLevelText != null) solvedLevelText.text = $"Level {levelNumber}";
            if (solvedTimeText != null)
            {
                int total = Mathf.FloorToInt(Mathf.Max(0f, finishSeconds));
                solvedTimeText.text = $"Nailed it! You finished in {total / 60}:{total % 60:00}.";
            }

            if (solvedPreviewImage != null)
            {
                solvedPreviewImage.texture = previewTex;
                solvedPreviewImage.gameObject.SetActive(previewTex != null);
            }

            if (solvedPlayNextLabel != null) solvedPlayNextLabel.text = hasNext ? "Play next" : "All Levels";
            solvedPopup.SetActive(true);
        }

        private void RestartOrStayOnBoard()
        {
            if (gameplayPanel != null) gameplayPanel.SetActive(true);
            zipBoard?.RestartLevel();
        }

        private void HandleSolvedReplay()
        {
            if (solvedPopup != null) solvedPopup.SetActive(false);
            if (gameplayPanel != null) gameplayPanel.SetActive(true);
            zipBoard?.RestartLevel();
        }

        private void HandleSolvedPlayNext()
        {
            if (activeLevelNumber < levels.Count) StartLevel(activeLevelNumber + 1);
            else ShowLevelSelect();
        }

        private void OpenHowToPlay()
        {
            if (howToPlayPopup == null) return;
            zipBoard?.SetPaused(true);
            howToPlayPopup.SetActive(true);
            PlayTutorialAnimation();
        }

        private void CloseHowToPlay()
        {
            if (tutorialCoroutine != null)
            {
                StopCoroutine(tutorialCoroutine);
                tutorialCoroutine = null;
            }
            if (howToPlayPopup != null) howToPlayPopup.SetActive(false);
            zipBoard?.SetPaused(false);
        }

        private void PlayTutorialAnimation()
        {
            if (miniPathContainer == null) return;
            if (tutorialSegs.Count == 0)
            {
                for (int i = 0; i < TutorialSPath.Length - 1; i++)
                {
                    tutorialSegs.Add(CreateTutorialImage($"Seg_{i}", squareSprite));
                    tutorialJoints.Add(CreateTutorialImage($"Joint_{i}", circleSprite));
                }
                tutorialTip = CreateTutorialImage("Tip", circleSprite);
            }

            if (tutorialCoroutine != null) StopCoroutine(tutorialCoroutine);
            tutorialCoroutine = StartCoroutine(AnimateTutorialRoutine());
        }

        private Image CreateTutorialImage(string objName, Sprite sprite)
        {
            GameObject obj = new GameObject(objName, typeof(Image));
            obj.transform.SetParent(miniPathContainer, false);
            Image img = obj.GetComponent<Image>();
            img.sprite = sprite;
            img.color = CompletedBg;
            img.raycastTarget = false;
            obj.SetActive(false);
            return img;
        }

        private IEnumerator AnimateTutorialRoutine()
        {
            if (miniCellCenters == null || miniCellCenters.Length < 9) yield break;

            yield return null;
            Canvas.ForceUpdateCanvases();

            float thickness = miniCellCenters[0] != null && miniCellCenters[0].rect.width > 10f
                ? miniCellCenters[0].rect.width * 0.64f
                : 48f;

            for (int i = 0; i < tutorialJoints.Count; i++)
            {
                tutorialSegs[i].gameObject.SetActive(false);
                tutorialJoints[i].gameObject.SetActive(false);
                tutorialJoints[i].rectTransform.sizeDelta = new Vector2(thickness, thickness);
            }
            if (tutorialTip != null)
            {
                tutorialTip.rectTransform.sizeDelta = new Vector2(thickness, thickness);
                tutorialTip.gameObject.SetActive(true);
            }

            Vector2[] pts = new Vector2[TutorialSPath.Length];
            for (int i = 0; i < TutorialSPath.Length; i++)
            {
                pts[i] = miniPathContainer.InverseTransformPoint(miniCellCenters[TutorialSPath[i]].position);
            }

            int totalSegs = pts.Length - 1;
            const float duration = 1.6f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / duration) * totalSegs;
                int activeSeg = Mathf.Min(totalSegs - 1, Mathf.FloorToInt(progress));
                float segT = Mathf.Clamp01(progress - activeSeg);

                for (int i = 0; i <= activeSeg; i++)
                {
                    Vector2 a = pts[i];
                    Vector2 b = Vector2.Lerp(a, pts[i + 1], i < activeSeg ? 1f : segT);
                    Vector2 diff = b - a;

                    RectTransform segRect = tutorialSegs[i].rectTransform;
                    segRect.anchoredPosition = (a + b) * 0.5f;
                    segRect.sizeDelta = Mathf.Abs(diff.x) >= Mathf.Abs(diff.y)
                        ? new Vector2(diff.magnitude, thickness)
                        : new Vector2(thickness, diff.magnitude);

                    tutorialSegs[i].gameObject.SetActive(true);
                    tutorialJoints[i].rectTransform.anchoredPosition = a;
                    tutorialJoints[i].gameObject.SetActive(true);
                }

                if (tutorialTip != null) tutorialTip.rectTransform.anchoredPosition = Vector2.Lerp(pts[activeSeg], pts[activeSeg + 1], segT);
                yield return null;
            }

            for (int i = 0; i < totalSegs; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[i + 1];
                Vector2 diff = b - a;
                RectTransform segRect = tutorialSegs[i].rectTransform;
                segRect.anchoredPosition = (a + b) * 0.5f;
                segRect.sizeDelta = Mathf.Abs(diff.x) >= Mathf.Abs(diff.y)
                    ? new Vector2(diff.magnitude, thickness)
                    : new Vector2(thickness, diff.magnitude);
                tutorialSegs[i].gameObject.SetActive(true);
                tutorialJoints[i].rectTransform.anchoredPosition = a;
                tutorialJoints[i].gameObject.SetActive(true);
            }
            if (tutorialTip != null) tutorialTip.rectTransform.anchoredPosition = pts[pts.Length - 1];

            tutorialCoroutine = null;
        }

        private void ApplyResponsiveLayout()
        {
            lastScreenW = Screen.width;
            lastScreenH = Screen.height;
            bool isPortrait = Screen.height >= Screen.width;

            if (canvasScaler != null) canvasScaler.matchWidthOrHeight = isPortrait ? 0f : 1f;

            if (levelSelectGrid != null)
            {
                levelSelectGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                levelSelectGrid.constraintCount = isPortrait ? 3 : 5;
            }

            if (landscapeSidePanel != null) landscapeSidePanel.SetActive(!isPortrait);

            if (isPortrait)
            {
                Reparent(statusRowRect, portraitStatusSlot);
                Reparent(howToPlayBtnRect, portraitFooterSlot);
                Reparent(bottomButtonsRect, portraitFooterSlot);
                if (zipBoard != null && portraitBoardViewport != null) zipBoard.SetViewportRect(portraitBoardViewport);
            }
            else
            {
                Reparent(statusRowRect, landscapeSideControlsSlot);
                Reparent(howToPlayBtnRect, landscapeSideControlsSlot);
                Reparent(bottomButtonsRect, landscapeSideControlsSlot);
                if (zipBoard != null && landscapeBoardViewport != null) zipBoard.SetViewportRect(landscapeBoardViewport);
            }
        }

        private static void Reparent(RectTransform child, RectTransform slot)
        {
            if (child != null && slot != null && child.parent != slot) child.SetParent(slot, false);
        }
    }
}
