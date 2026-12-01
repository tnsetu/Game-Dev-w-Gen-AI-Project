using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    [Header("References")]
    public EnemyAI enemy;
    [Tooltip("The panel holding the restart button. Keep it disabled in the scene.")]
    public GameObject restartScreen;
    [Tooltip("Optional: a TextMeshPro text on the restart screen for the win / lose message.")]
    public TMP_Text resultText;
    [Tooltip("The pause panel. Keep it disabled in the scene.")]
    public GameObject pauseScreen;

    [Header("Messages")]
    [TextArea] public string winMessage = "You have rid the town of the enemy.\nYou are victorious!";
    [TextArea] public string loseMessage = "Your dagger was no match for the enemy.\nYou have been defeated!";

    [Header("Keyboard")]
    public KeyCode pauseKey = KeyCode.Escape;
    [Tooltip("Press this to restart at any time (handy while testing).")]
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
        if (resultText != null) resultText.text = message ?? (playerWon ? winMessage : loseMessage);
        if (restartScreen != null) restartScreen.SetActive(true);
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