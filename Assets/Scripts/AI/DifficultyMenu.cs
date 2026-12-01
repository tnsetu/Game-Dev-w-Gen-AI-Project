using System;
using System.Collections.Generic;
using UnityEngine;

public enum Difficulty { Easy, Normal, Hard }

[DefaultExecutionOrder(-100)]   
public class DifficultyMenu : MonoBehaviour
{
    [Serializable]
    public class Profile
    {
        [Tooltip("Cave count, min cave spacing, min sword distance, min sword-to-lair distance.")]
        public float cavesAndSwordDistances = 1f;
        [Tooltip("Min lair distance and hiding spot count.")]
        public float lairAndHiding = 1f;
        [Tooltip("Initial wall percent. Keep this near 1: much above ~50% walls, most maps are " +
                 "too cramped to pass the generator's checks.")]
        public float walls = 1f;
        [Tooltip("Enemy strength. Above 1 = faster, sees further, smarter; below 1 = weaker.")]
        public float enemy = 1f;
    }

    [Header("References")]
    [Tooltip("The start screen panel on the Canvas (keep it active in the scene).")]
    public GameObject startScreen;
    public LevelManager levelManager;
    public MapGenerator map;
    public PlayerController player;

    [Header("Multipliers per difficulty")]
    public Profile easy = new Profile { cavesAndSwordDistances = 0.75f, lairAndHiding = 1.25f, walls = 1.1f, enemy = 0.75f };
    public Profile normal = new Profile();
    public Profile hard = new Profile { cavesAndSwordDistances = 1.25f, lairAndHiding = 0.75f, walls = 0.75f, enemy = 1.25f };

    public static Difficulty Current { get; private set; } = Difficulty.Normal;
    public static bool HasChosen { get; set; }
    public static bool IsOpen { get; private set; }

    void Awake()
    {
        if (levelManager == null) levelManager = FindAnyObjectByType<LevelManager>();
        if (map == null) map = FindAnyObjectByType<MapGenerator>();
        if (player == null) player = FindAnyObjectByType<PlayerController>();

        levelManager.enabled = false;
    }

    void Start()
    {
        if (HasChosen)
        {
            Begin(Current);        
            return;
        }
        IsOpen = true;
        player.canMove = false;
        if (startScreen != null) startScreen.SetActive(true);
    }

    void OnDestroy() => IsOpen = false;

    public void ChooseEasy() => Choose(Difficulty.Easy);
    public void ChooseNormal() => Choose(Difficulty.Normal);
    public void ChooseHard() => Choose(Difficulty.Hard);

    void Choose(Difficulty d)
    {
        Current = d;
        HasChosen = true;
        Begin(d);
    }

    void Begin(Difficulty d)
    {
        IsOpen = false;
        if (startScreen != null) startScreen.SetActive(false);

        var p = d == Difficulty.Easy ? easy : d == Difficulty.Hard ? hard : normal;
        ApplyToMap(p);
        foreach (var level in levelManager.levels)
            if (level.enemy != null) ApplyToEnemy(level.enemy, p.enemy);

        levelManager.enabled = true;   
    }

    void ApplyToMap(Profile p)
    {
        float a = p.cavesAndSwordDistances, b = p.lairAndHiding;

        map.caveCount = Mathf.Max(1, Mathf.RoundToInt(map.caveCount * a));
        map.minCaveSpacing = Mathf.Max(1, Mathf.RoundToInt(map.minCaveSpacing * a));
        map.minSwordDistance = Mathf.Max(1, Mathf.RoundToInt(map.minSwordDistance * a));
        map.minSwordToLairDistance = Mathf.Max(1, Mathf.RoundToInt(map.minSwordToLairDistance * a));

        map.minLairDistance = Mathf.Max(1, Mathf.RoundToInt(map.minLairDistance * b));
        map.hidingSpotCount = Mathf.Max(0, Mathf.RoundToInt(map.hidingSpotCount * b));
        map.initialWallPercent = Mathf.Clamp(Mathf.RoundToInt(map.initialWallPercent * p.walls), 0, 100);
    }

    static void ApplyToEnemy(EnemyAI e, float m)
    {
        e.patrolSpeed *= m;
        e.investigateSpeed *= m;
        e.searchSpeed *= m;
        e.chaseSpeed *= m;
        e.fleeSpeed *= m;

        e.visionRange *= m;
        e.hiddenDetectionRange *= m;
        e.directChaseRange *= m;
        e.fleeTriggerRange *= m;

        e.loseSightTime *= m;
        e.searchDuration *= m;

        e.chaseRepathInterval /= m;
        e.repathInterval /= m;

        e.dangerRadius *= m;
        e.dangerPenalty = Mathf.RoundToInt(e.dangerPenalty * m);
        e.emergeDistance *= m;
        e.emergeUnseenTime *= m;
    }
}