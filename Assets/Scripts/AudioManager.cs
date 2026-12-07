using UnityEngine;

public class AudioManager : MonoBehaviour
{
    [SerializeField] private AudioSource sfxSource;
    [SerializeField] private AudioClip cellPaintClip;
    [SerializeField] private AudioClip levelCompleteClip;

    [Range(0f, 1f)][SerializeField] private float cellPaintVolume = 0.8f;
    [Range(0f, 1f)][SerializeField] private float levelCompleteVolume = 1f;

    public void PlayCellPaint()
    {
        if (sfxSource != null && cellPaintClip != null)
        {
            sfxSource.PlayOneShot(cellPaintClip, cellPaintVolume);
        }
    }

    public void PlayLevelComplete()
    {
        if (sfxSource != null && levelCompleteClip != null)
        {
            sfxSource.PlayOneShot(levelCompleteClip, levelCompleteVolume);
        }
    }
}
