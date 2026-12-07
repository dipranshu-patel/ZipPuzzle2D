using System.Collections;
using TMPro;
using UnityEngine;

namespace ZipPuzzle
{
    public class CellTile : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private SpriteRenderer backgroundRenderer;
        [SerializeField] private SpriteRenderer redFlashRenderer;
        [SerializeField] private GameObject numberBadgeRoot;
        [SerializeField] private SpriteRenderer numberCircleRenderer;
        [SerializeField] private TMP_Text numberText;

        [Header("Light Blue Theme Colors")]
        [SerializeField] private Color defaultTileColor = new Color(0.949f, 0.965f, 0.988f, 1f);  // #F2F6FC
        [SerializeField] private Color visitedTileColor = new Color(0.878f, 0.941f, 0.996f, 1f);  // #E0F0FE
        [SerializeField] private Color numberCircleColor = new Color(0.09f, 0.11f, 0.14f, 1f);    // #171C24
        [SerializeField] private Color redFlashColor = new Color(0.95f, 0.25f, 0.25f, 0.85f);

        private Coroutine flashCoroutine;

        public Vector2Int GridPos { get; private set; }
        public int NumberValue { get; private set; }

        public void Setup(int x, int y, int numberValue, float tileVisualSize)
        {
            GridPos = new Vector2Int(x, y);
            NumberValue = numberValue;

            float baseSpriteWidth = 1f;
            if (backgroundRenderer != null && backgroundRenderer.sprite != null)
            {
                float candidateWidth = backgroundRenderer.drawMode != SpriteDrawMode.Simple
                    ? backgroundRenderer.size.x
                    : backgroundRenderer.sprite.bounds.size.x;
                if (candidateWidth > 0.001f) baseSpriteWidth = candidateWidth;
            }

            float uniformScale = tileVisualSize / baseSpriteWidth;
            transform.localScale = new Vector3(uniformScale, uniformScale, 1f);

            if (backgroundRenderer != null)
            {
                backgroundRenderer.sortingOrder = 1;
                backgroundRenderer.color = defaultTileColor;
            }

            if (redFlashRenderer != null)
            {
                redFlashRenderer.gameObject.SetActive(true);
                redFlashRenderer.sortingOrder = 2;
                redFlashRenderer.color = new Color(redFlashColor.r, redFlashColor.g, redFlashColor.b, 0f);
                redFlashRenderer.enabled = false;
            }

            bool hasNumber = numberValue > 0;
            if (numberBadgeRoot != null)
            {
                numberBadgeRoot.SetActive(hasNumber);
            }

            if (hasNumber)
            {
                if (numberCircleRenderer != null)
                {
                    numberCircleRenderer.sortingOrder = 4;
                    numberCircleRenderer.color = numberCircleColor;
                }

                if (numberText != null)
                {
                    numberText.text = numberValue.ToString();
                    MeshRenderer tmpMesh = numberText.GetComponent<MeshRenderer>();
                    if (tmpMesh != null)
                    {
                        tmpMesh.sortingOrder = 5;
                    }
                }
            }
        }

        public void SetVisited(bool visited)
        {
            if (backgroundRenderer != null)
            {
                backgroundRenderer.color = visited ? visitedTileColor : defaultTileColor;
            }
        }

        public void FlashRedOnce(float duration = 1f)
        {
            if (redFlashRenderer == null) return;

            redFlashRenderer.gameObject.SetActive(true);
            if (flashCoroutine != null)
            {
                StopCoroutine(flashCoroutine);
            }
            flashCoroutine = StartCoroutine(FlashRoutine(duration));
        }

        public void ClearFlash()
        {
            if (flashCoroutine != null)
            {
                StopCoroutine(flashCoroutine);
                flashCoroutine = null;
            }

            if (redFlashRenderer != null)
            {
                redFlashRenderer.enabled = false;
            }
        }

        private IEnumerator FlashRoutine(float duration)
        {
            redFlashRenderer.enabled = true;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float alphaFactor = t < 0.2f ? (t / 0.2f) : (1f - (t - 0.2f) / 0.8f);
                Color c = redFlashColor;
                c.a = redFlashColor.a * Mathf.Clamp01(alphaFactor);
                redFlashRenderer.color = c;
                yield return null;
            }

            redFlashRenderer.enabled = false;
            flashCoroutine = null;
        }
    }
}
