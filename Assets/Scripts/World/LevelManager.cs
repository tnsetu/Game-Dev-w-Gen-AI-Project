using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

[DefaultExecutionOrder(-50)]   
public class LevelManager : MonoBehaviour
{
    [Serializable]
    public class Level
    {
        [Tooltip("This level's enemy: a separate Enemy object in the scene, tuned in its EnemyAI Inspector.")]
        public EnemyAI enemy;
        [Tooltip("Leave blank to pick a random unused name from Enemy Names.")]
        public string enemyName;
    }

    [Header("References")]
    public MapGenerator map;
    public PlayerController player;
    public GameManager gameManager;

    [Header("Levels (in order)")]
    public List<Level> levels = new List<Level>();

    [Header("Names (from the original text adventure)")]
    public List<string> enemyNames = new List<string> { "Hollow", "Devil", "Demon", "Ghoul", "Homunculus" };
    public List<string> swordNames = new List<string> { "Zanpakuto", "Nichirin", "Lostvayne", "Wado", "Excalibur" };

    [Header("On-screen text (optional TextMeshPro texts on the Canvas)")]
    public TMP_Text messageText;
    public TMP_Text levelText;
    public float messageDuration = 5f;

    [Header("Messages ({0} = enemy, {1} = sword)")]
    [TextArea]
    public string levelIntro =
        "Rumour has it that a {0} is terrifying the nearby village.\nSomewhere in these caves lies the legendary {1}.";
    [TextArea]
    public string swordFound =
        "You discard your silly old dagger and take the {1}!";
    [TextArea]
    public string enemyHides =
        "The {0} slams the door of its house behind it!\nWait for it to come back out...";
    [TextArea]
    public string enemyEmerges =
        "The {0} deems it safe to come out...";
    [TextArea]
    public string enemyDefeated =
        "The {0} flees no more - it is defeated!\nIts house stands open. Enter it to go deeper.";
    [Tooltip("Shown at the start of level 2 onwards. {0} = last enemy, {1} = last sword, " +
             "{2} = new sword, {3} = new enemy.")]
    [TextArea]
    public string swordBroke =
        "You defeated the {0} with the {1} but it broke!\nOnly a {2} can defeat the lurking {3}...";
    [TextArea]
    public string finalVictory =
        "You have rid the land of the {0} and every monster before it.\nYou are victorious!";
    [TextArea]
    public string defeat =
        "Your dagger was no match for the {0}.\nYou have been defeated!";

    public int CurrentLevel { get; private set; }  
    public string CurrentEnemyName { get; private set; }
    public string CurrentSwordName { get; private set; }
    public string LastEnemyName { get; private set; }
    public string LastSwordName { get; private set; }

    readonly List<string> usedEnemyNames = new List<string>();
    readonly List<string> usedSwordNames = new List<string>();
    EnemyAI activeEnemy;
    bool houseOpen;
    Coroutine messageRoutine;

    void Awake()
    {
        if (map == null) map = FindAnyObjectByType<MapGenerator>();
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (gameManager == null) gameManager = FindAnyObjectByType<GameManager>();

        if (player != null)
            player.OnSwordPickedUp += sword =>
                ShowMessage(string.Format(swordFound, CurrentEnemyName, sword));

        foreach (var level in levels)
            if (level.enemy != null) level.enemy.gameObject.SetActive(false);
    }

    void Start()
    {
        if (levels.Count == 0 || levels[0].enemy == null)
        {
            Debug.LogError("[LevelManager] Add at least one level with an enemy assigned.");
            return;
        }
        StartLevel(0);
    }

    void StartLevel(int index)
    {
        CurrentLevel = index;
        houseOpen = false;
        var level = levels[index];

        LastEnemyName = CurrentEnemyName;
        LastSwordName = CurrentSwordName;

        if (activeEnemy != null)
        {
            activeEnemy.OnCaughtPlayer -= HandleCaught;
            activeEnemy.OnStateChanged -= HandleEnemyStateChanged;
            activeEnemy.gameObject.SetActive(false);
        }
        activeEnemy = level.enemy;
        activeEnemy.gameObject.SetActive(true);
        activeEnemy.OnCaughtPlayer += HandleCaught;
        activeEnemy.OnStateChanged += HandleEnemyStateChanged;

        CurrentEnemyName = string.IsNullOrEmpty(level.enemyName)
            ? PickUnused(enemyNames, usedEnemyNames)
            : level.enemyName;
        CurrentSwordName = PickUnused(swordNames, usedSwordNames);

        player.ResetForNewLevel();
        map.enemy = activeEnemy.transform;
        map.seedOffset = index * 1000;  
        map.Generate();

        if (map.SpawnedSword != null)
        {
            var pickup = map.SpawnedSword.GetComponent<SwordPickup>();
            if (pickup != null) pickup.swordName = CurrentSwordName;
        }

        if (levelText != null) levelText.text = $"Level {index + 1} / {levels.Count}";

        ShowMessage(index == 0
            ? string.Format(levelIntro, CurrentEnemyName, CurrentSwordName)
            : string.Format(swordBroke, LastEnemyName, LastSwordName, CurrentSwordName, CurrentEnemyName));
    }

    void HandleCaught(bool playerWon)
    {
        if (!playerWon)
        {
            gameManager.ShowEndScreen(false, string.Format(defeat, CurrentEnemyName, CurrentSwordName));
            return;
        }

        activeEnemy.gameObject.SetActive(false);

        bool lastLevel = CurrentLevel >= levels.Count - 1;
        if (lastLevel)
        {
            player.canMove = false;
            gameManager.ShowEndScreen(true, string.Format(finalVictory, CurrentEnemyName, CurrentSwordName));
            return;
        }

        OpenHouse();
        ShowMessage(string.Format(enemyDefeated, CurrentEnemyName, CurrentSwordName));
    }

    void HandleEnemyStateChanged(EnemyState oldState, EnemyState newState)
    {
        if (newState == EnemyState.Hide)
            ShowMessage(string.Format(enemyHides, CurrentEnemyName, CurrentSwordName));
        else if (oldState == EnemyState.Hide)
            ShowMessage(string.Format(enemyEmerges, CurrentEnemyName, CurrentSwordName));
    }

    void OpenHouse()
    {
        var house = map.SpawnedHouse;
        if (house == null) return;

        foreach (var col in house.GetComponents<Collider2D>()) col.isTrigger = true;
        var entrance = house.GetComponent<HouseEntrance>();
        if (entrance == null) entrance = house.AddComponent<HouseEntrance>();
        entrance.levelManager = this;

        var sprite = house.GetComponent<SpriteRenderer>();
        if (sprite != null) sprite.color = Color.Lerp(sprite.color, Color.yellow, 0.5f);

        houseOpen = true;
    }

    public void EnterHouse()
    {
        if (!houseOpen) return;
        houseOpen = false;
        StartLevel(CurrentLevel + 1);
    }

    static string PickUnused(List<string> pool, List<string> used)
    {
        if (pool == null || pool.Count == 0) return "???";
        var options = pool.FindAll(s => !used.Contains(s));
        if (options.Count == 0)   
        {
            used.Clear();
            options = new List<string>(pool);
        }
        var pick = options[UnityEngine.Random.Range(0, options.Count)];
        used.Add(pick);
        return pick;
    }

    void ShowMessage(string message)
    {
        if (messageText == null) { Debug.Log(message); return; }
        if (messageRoutine != null) StopCoroutine(messageRoutine);
        messageRoutine = StartCoroutine(MessageRoutine(message));
    }

    IEnumerator MessageRoutine(string message)
    {
        messageText.text = message;
        messageText.gameObject.SetActive(true);
        yield return new WaitForSeconds(messageDuration);   
        messageText.gameObject.SetActive(false);
    }
}