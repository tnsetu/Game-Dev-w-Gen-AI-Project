using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    [Header("References")]
    public EnemyAI enemy;
    public GameObject restartScreen;
    public TMP_Text resultText;
    public GameObject pauseScreen;

    [Header("End screen fade")]
    public float endScreenDelay = 0.75f;
    public float endScreenFadeTime = 1.5f;

    [Header("Keyboard")]
    public KeyCode pauseKey = KeyCode.Escape;
    public KeyCode restartKey = KeyCode.R;

    public bool IsPaused { get; private set; }
    public bool IsGameOver { get; private set; }

    void Awake()
    {
        Time.timeScale = 1f;   
        AudioListener.pause = false;
        if (restartScreen != null) restartScreen.SetActive(false);
        if (pauseScreen != null) pauseScreen.SetActive(false);
    }

    void OnEnable()
    {
        if (FindAnyObjectByType<LevelManager>() != null) return;
        if (enemy != null) enemy.OnCaughtPlayer += HandleGameOver;
    }

    void OnDisable()
    {
        if (enemy != null) enemy.OnCaughtPlayer -= HandleGameOver;
    }

    void Update()
    {
        if (DifficultyMenu.IsOpen) return;   
        if (Input.GetKeyDown(pauseKey) && !IsGameOver) TogglePause();
        if (Input.GetKeyDown(restartKey)) Restart();
    }

    public void TogglePause()
    {
        if (IsPaused) Resume();
        else Pause();
    }

    public void Pause()
    {
        if (IsGameOver) return;
        IsPaused = true;
        Time.timeScale = 0f;   
        AudioListener.pause = true;   
        if (pauseScreen != null) pauseScreen.SetActive(true);
    }

    public void Resume()
    {
        IsPaused = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        if (pauseScreen != null) pauseScreen.SetActive(false);
    }

    void HandleGameOver(bool playerWon) => ShowEndScreen(playerWon);

    public void ShowEndScreen(bool playerWon, string message = null)
    {
        IsGameOver = true;
        IsPaused = false;
        if (pauseScreen != null) pauseScreen.SetActive(false);
        if (resultText != null && message != null) resultText.text = message;
        if (restartScreen != null) StartCoroutine(FadeIn(restartScreen));
    }

    IEnumerator FadeIn(GameObject panel)
    {
        var group = panel.GetComponent<CanvasGroup>();
        if (group == null) group = panel.AddComponent<CanvasGroup>();

        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;
        panel.SetActive(true);

        if (endScreenDelay > 0f) yield return new WaitForSecondsRealtime(endScreenDelay);

        for (float t = 0f; t < endScreenFadeTime; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.SmoothStep(0f, 1f, t / endScreenFadeTime);
            yield return null;
        }

        group.alpha = 1f;
        group.interactable = true;
        group.blocksRaycasts = true;
    }

    public void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void MainMenu()
    {
        DifficultyMenu.HasChosen = false;
        Restart();
    }

    public void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}