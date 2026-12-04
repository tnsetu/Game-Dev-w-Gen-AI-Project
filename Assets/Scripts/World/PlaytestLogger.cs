using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public class PlaytestLogger : MonoBehaviour
{
    public string participantId = "P01";
    public string condition = "baseline";
    public PlayerController player;
    public LevelManager levelManager;
    public MapGenerator map;

    const string Header =
        "participant,condition,difficulty,level,seed,outcome,seconds_to_sword,seconds_total," +
        "chases_started,flees_started,escapes_home,seconds_hidden,seconds_sprinting," +
        "pct_patrol,pct_investigate,pct_chase,pct_search,pct_flee,pct_hide";

    string filePath;
    EnemyAI enemy;
    float levelStart, swordTime;
    int chases, flees, escapes;
    float hidden, sprinting;
    readonly Dictionary<EnemyState, float> stateTime = new Dictionary<EnemyState, float>();
    bool levelOpen;

    public bool LevelOpen => levelOpen;
    public float LevelSeconds => levelOpen ? Time.time - levelStart : 0f;

    void Awake()
    {
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (levelManager == null) levelManager = FindAnyObjectByType<LevelManager>();
        if (map == null) map = FindAnyObjectByType<MapGenerator>();
        filePath = Path.Combine(Application.persistentDataPath, "playtests.csv");
        if (!File.Exists(filePath)) File.WriteAllText(filePath, Header + "\n");
        Debug.Log($"[Playtest] Logging to {filePath}");
    }

    void OnEnable() { if (player != null) player.OnSwordPickedUp += OnSword; }
    void OnDisable() { if (player != null) player.OnSwordPickedUp -= OnSword; }

    void Update()
    {
        var current = FindAnyObjectByType<EnemyAI>();
        if (current != null && current != enemy) BeginLevel(current);
        if (!levelOpen || enemy == null || !enemy.isActiveAndEnabled) return;

        float dt = Time.deltaTime;
        stateTime[enemy.CurrentState] = stateTime.TryGetValue(enemy.CurrentState, out var t) ? t + dt : dt;
        if (player.IsHidden) hidden += dt;
        if (player.IsSprinting) sprinting += dt;
    }

    void BeginLevel(EnemyAI newEnemy)
    {
        if (enemy != null)
        {
            enemy.OnStateChanged -= OnStateChanged;
            enemy.OnCaughtPlayer -= OnCaught;
        }
        enemy = newEnemy;
        enemy.OnStateChanged += OnStateChanged;
        enemy.OnCaughtPlayer += OnCaught;

        levelStart = Time.time;
        swordTime = -1f;
        chases = flees = escapes = 0;
        hidden = sprinting = 0f;
        stateTime.Clear();
        levelOpen = true;
    }

    void OnSword(string _) { if (levelOpen && swordTime < 0) swordTime = Time.time - levelStart; }

    void OnStateChanged(EnemyState from, EnemyState to)
    {
        if (to == EnemyState.Chase) chases++;
        if (to == EnemyState.Flee) flees++;
        if (from == EnemyState.Flee && to == EnemyState.Hide) escapes++;   
    }

    void OnCaught(bool playerWon) => EndLevel(playerWon ? "win" : "lose");

    public void EndLevelExternally(string outcome) => EndLevel(outcome);

    void OnApplicationQuit() { if (levelOpen) EndLevel("quit"); }

    void EndLevel(string outcome)
    {
        if (!levelOpen) return;
        levelOpen = false;

        float total = Time.time - levelStart;
        float stateSum = Mathf.Max(0.001f, stateTime.Values.Sum());
        string Pct(EnemyState s) => (100f * (stateTime.TryGetValue(s, out var v) ? v : 0f) / stateSum).ToString("F1");

        string difficulty = DifficultyMenu.HasChosen ? DifficultyMenu.Current.ToString() : "Normal";
        int level = levelManager != null ? levelManager.CurrentLevel + 1 : 1;
        int seed = map != null ? map.CurrentSeed : 0;

        string row = string.Join(",", participantId, condition, difficulty, level, seed, outcome,
            swordTime < 0 ? "" : swordTime.ToString("F1"), total.ToString("F1"),
            chases, flees, escapes, hidden.ToString("F1"), sprinting.ToString("F1"),
            Pct(EnemyState.Patrol), Pct(EnemyState.Investigate), Pct(EnemyState.Chase),
            Pct(EnemyState.Search), Pct(EnemyState.Flee), Pct(EnemyState.Hide));

        File.AppendAllText(filePath, row + "\n");
        Debug.Log($"[Playtest] {row}");
    }
}