using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BotPlayer : MonoBehaviour
{
    public enum Persona { Rusher, Sneak, Explorer }

    [Header("Batch")]
    public bool runOnPlay = false;
    public Persona[] personas = { Persona.Rusher, Persona.Sneak, Persona.Explorer };
    public Difficulty[] difficulties = { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard };
    public int runsPerPersona = 30;
    public float timeScale = 3f;
    public float maxSecondsPerLevel = 120f;
    public bool muteAudio = true;
    public int startAtGame = 85;

    [Header("Experiment (ablation): -1 keeps the normal value")]
    public string conditionLabel = "baseline";
    public int dangerPenaltyOverride = -1;
    public float chaseRepathIntervalOverride = -1f;

    [Header("Behaviour")]
    public float threatDistance = 6f;
    public float arriveDistance = 0.3f;

    [Header("Ambush")]
    public float ambushDelay = 5f;
    public float pounceDistance = 3f;

    [Header("References")]
    public PlayerController player;
    public MapGenerator map;
    public GameManager gameManager;
    public DifficultyMenu difficultyMenu;
    public PlaytestLogger logger;

    static int runIndex;
    static bool finished;
    static bool batchStarted;   

    int TotalRuns => Mathf.Max(1, personas.Length * difficulties.Length * runsPerPersona);
    Persona CurrentPersona => personas[(runIndex / runsPerPersona) % personas.Length];
    Difficulty CurrentDifficulty => difficulties[Mathf.Min(difficulties.Length - 1,
                                     runIndex / (runsPerPersona * personas.Length))];

    enum Mode { Explore, Flee, Hide, Hunt, Ambush, EnterHouse }
    Mode mode;
    readonly HashSet<Vector2Int> visitedCaves = new HashSet<Vector2Int>();
    List<Vector2Int> path = new List<Vector2Int>();
    int pathIndex;
    Vector2Int pathGoal = new Vector2Int(-1, -1);
    float repathTimer, calmTimer;
    Vector2Int? fleeTarget, ambushTarget, caveTarget;
    float caveTimer;
    float emergedTimer;

    readonly HashSet<Vector2Int> blocked = new HashSet<Vector2Int>();
    GridPathfinder botPathfinder;
    bool houseWasOpen;

    Vector2 progressPos;
    float progressTimer, unstickTimer;
    int stuckCount;
    EnemyAI enemy;
    bool switching;

    [ContextMenu("Reset Batch")]
    void ResetBatch() { runIndex = 0; finished = false; batchStarted = false; Debug.Log("[Bot] Batch reset."); }

    void Start()
    {
        if (!runOnPlay || finished) { enabled = false; return; }
        if (!batchStarted)
        {
            batchStarted = true;
            runIndex = Mathf.Clamp(startAtGame - 1, 0, TotalRuns - 1);
        }

        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (map == null) map = FindAnyObjectByType<MapGenerator>();
        if (gameManager == null) gameManager = FindAnyObjectByType<GameManager>();
        if (difficultyMenu == null) difficultyMenu = FindAnyObjectByType<DifficultyMenu>();
        if (logger == null) logger = FindAnyObjectByType<PlaytestLogger>();

        if (DifficultyMenu.HasChosen && DifficultyMenu.Current != CurrentDifficulty)
        {
            DifficultyMenu.HasChosen = false;
            gameManager.Restart();
            return;
        }

        player.botControlled = true;
        Time.timeScale = timeScale;
        AudioListener.volume = muteAudio ? 0f : 1f;
        if (logger != null) { logger.participantId = CurrentPersona.ToString(); logger.condition = conditionLabel; }

        Debug.Log($"[Bot] Game {runIndex + 1}/{TotalRuns}: {CurrentPersona}, {CurrentDifficulty}, {conditionLabel}");
    }

    void Update()
    {
        if (switching) return;

        if (DifficultyMenu.IsOpen && difficultyMenu != null)
        {
            switch (CurrentDifficulty)
            {
                case Difficulty.Easy: difficultyMenu.ChooseEasy(); break;
                case Difficulty.Hard: difficultyMenu.ChooseHard(); break;
                default: difficultyMenu.ChooseNormal(); break;
            }
            Time.timeScale = timeScale;
            return;
        }

        if (gameManager.IsGameOver) { StartCoroutine(NextGame(null)); return; }
        if (logger != null && logger.LevelOpen && logger.LevelSeconds > maxSecondsPerLevel)
        {
            StartCoroutine(NextGame("timeout"));
            return;
        }
        if (map.Grid == null || map.Pathfinder == null) { Stop(); return; }

        var active = FindAnyObjectByType<EnemyAI>();
        if (active != enemy) { enemy = active; NewLevel(); }
        if (enemy == null && !houseWasOpen) { houseWasOpen = true; ScanBlocked(); }   
        ApplyExperimentOverrides();

        Think();
    }

    void NewLevel()
    {
        visitedCaves.Clear();
        mode = Mode.Explore;
        fleeTarget = ambushTarget = caveTarget = null;
        pathGoal = new Vector2Int(-1, -1);
        stuckCount = 0; unstickTimer = 0f;
        houseWasOpen = false;
        botPathfinder = new GridPathfinder(map.width, map.height, BotWalkable);
        ScanBlocked();
    }

    void ApplyExperimentOverrides()
    {
        if (enemy == null) return;
        if (dangerPenaltyOverride >= 0) enemy.dangerPenalty = dangerPenaltyOverride;
        if (chaseRepathIntervalOverride > 0f) enemy.chaseRepathInterval = chaseRepathIntervalOverride;
    }

    void Think()
    {
        Persona persona = CurrentPersona;
        Vector2Int me = Cell(player.transform.position);

        if (enemy == null) { GoTo(map.HouseCell, false); return; }

        float dist = Vector2.Distance(player.transform.position, enemy.transform.position);
        bool hunting = enemy.CurrentState == EnemyState.Chase ||
                       enemy.CurrentState == EnemyState.Investigate;
        bool threatened = !player.HasSword && hunting && dist < threatDistance;

        if (!player.HasSword)
        {
            if (threatened && persona == Persona.Sneak) mode = Mode.Hide;
            else if (threatened) mode = Mode.Flee;
            else if (mode == Mode.Flee || mode == Mode.Hide)
            {
                calmTimer += Time.deltaTime;        
                if (calmTimer > 2f) { mode = Mode.Explore; calmTimer = 0f; fleeTarget = null; }
            }
            if (threatened) calmTimer = 0f;
        }
        else
        {
            bool exploreFirst = persona == Persona.Explorer && NextCave(me).HasValue;
            if (exploreFirst) mode = Mode.Explore;
            else if (enemy.CurrentState == EnemyState.Hide) { mode = Mode.Ambush; emergedTimer = 0f; }
            else if (mode == Mode.Ambush && enemy.CurrentState != EnemyState.Flee &&
                     emergedTimer < ambushDelay && dist > pounceDistance)
                emergedTimer += Time.deltaTime;   
            else mode = Mode.Hunt;
        }

        if (stuckCount >= 3)
        {
            stuckCount = 0;
            if (caveTarget.HasValue) visitedCaves.Add(caveTarget.Value);
            caveTarget = fleeTarget = ambushTarget = null;
        }

        switch (mode)
        {
            case Mode.Explore:
                {
                    if (!caveTarget.HasValue || visitedCaves.Contains(caveTarget.Value))
                    {
                        caveTarget = NextCave(me);
                        caveTimer = 0f;
                    }
                    if (caveTarget.HasValue)
                    {
                        caveTimer += Time.deltaTime;
                        float d = Vector2.Distance(player.transform.position, map.CellToWorld(caveTarget.Value));
                        if (d < 0.3f || caveTimer > 60f)     
                        {
                            visitedCaves.Add(caveTarget.Value);
                            caveTarget = null;
                        }
                        else GoTo(caveTarget.Value, persona == Persona.Rusher);
                    }
                    else if (!player.HasSword) visitedCaves.Clear();   
                    break;
                }
            case Mode.Flee:
                if (!fleeTarget.HasValue || Vector2.Distance(player.transform.position,
                        map.CellToWorld(fleeTarget.Value)) < 1f)
                    fleeTarget = PickFleeCell(me, enemy.transform.position);
                GoTo(fleeTarget.Value, true);
                break;

            case Mode.Hide:
                if (player.IsInBush) Stop();                       
                else GoTo(NearestOf(map.HidingSpots, me), false);
                break;

            case Mode.Hunt:
                ambushTarget = null;
                bool dash = persona == Persona.Rusher || dist < 4f;
                GoTo(Cell(enemy.transform.position), dash);
                break;

            case Mode.Ambush:
                if (!ambushTarget.HasValue) ambushTarget = PickAmbushCell(me);
                if (Vector2.Distance(player.transform.position, map.CellToWorld(ambushTarget.Value)) < 0.6f)
                    Stop();
                else GoTo(ambushTarget.Value, false);
                break;
        }
    }

    Vector2Int? NextCave(Vector2Int from)
    {
        Vector2Int start = Walkable(from);
        Vector2Int? best = null; int bestLen = int.MaxValue;
        foreach (var c in map.CaveCells)
        {
            if (visitedCaves.Contains(c)) continue;
            var p = botPathfinder.FindPath(start, Walkable(c));
            int len = p == null ? int.MaxValue - 1 : p.Count;
            if (len < bestLen) { bestLen = len; best = c; }
        }
        return best;
    }

    Vector2Int NearestOf(List<Vector2Int> cells, Vector2Int from)
    {
        Vector2Int best = from; float bestD = float.MaxValue;
        foreach (var c in cells)
        {
            float d = Vector2Int.Distance(from, c);
            if (d < bestD) { bestD = d; best = c; }
        }
        return best;
    }

    Vector2Int PickFleeCell(Vector2Int me, Vector2 enemyPos)
    {
        Vector2Int best = me; float bestScore = float.MinValue;
        for (int i = 0; i < 30; i++)
        {
            var c = map.RandomWalkableCellNear(me, 10);
            float score = Vector2.Distance(map.CellToWorld(c), enemyPos);
            if (score > bestScore) { bestScore = score; best = c; }
        }
        return best;
    }

    Vector2Int PickAmbushCell(Vector2Int me)
    {
        float min = enemy.emergeDistance + 1f, max = enemy.emergeDistance + 5f;
        foreach (var b in map.HidingSpots)
        {
            float d = Vector2Int.Distance(b, map.HouseCell);
            if (d >= min && d <= max) return b;
        }
        for (int i = 0; i < 200; i++)
        {
            var c = map.RandomWalkableCellNear(map.HouseCell, Mathf.CeilToInt(max));
            float d = Vector2Int.Distance(c, map.HouseCell);
            if (d >= min && d <= max) return c;
        }
        return map.PlayerSpawn;
    }

    void GoTo(Vector2Int goal, bool sprint)
    {
        Vector2 pos = player.transform.position;
        float dt = Time.deltaTime;

        if (unstickTimer > 0f)
        {
            unstickTimer -= dt;
            Vector2 centre = map.CellToWorld(Walkable(Cell(pos)));
            Vector2 back = centre - pos;
            player.botMove = back.magnitude > 0.05f ? back.normalized : Vector2.zero;
            player.botSprint = false;
            if (unstickTimer <= 0f) repathTimer = 0f;
            return;
        }

        repathTimer -= dt;
        if (goal != pathGoal) stuckCount = 0;   
        if (goal != pathGoal || repathTimer <= 0f)
        {
            Vector2Int start = Walkable(Cell(pos));
            path = botPathfinder.FindPath(start, Walkable(goal)) ?? new List<Vector2Int>();
            if (Vector2.Distance(pos, map.CellToWorld(start)) > 0.25f) path.Insert(0, start);
            pathIndex = 0;
            pathGoal = goal;
            repathTimer = 0.75f;
        }

        while (pathIndex < path.Count &&
               Vector2.Distance(pos, map.CellToWorld(path[pathIndex])) < arriveDistance)
            pathIndex++;

        Vector2 target = pathIndex < path.Count ? (Vector2)map.CellToWorld(path[pathIndex])
                                                : (Vector2)map.CellToWorld(goal);
        Vector2 dir = target - pos;
        player.botMove = dir.magnitude > 0.05f ? dir.normalized : Vector2.zero;
        player.botSprint = sprint;

        progressTimer += dt;
        if (progressTimer >= 1f)
        {
            float moved = Vector2.Distance(pos, progressPos);
            if (player.botMove != Vector2.zero && moved < 0.15f)
            {
                stuckCount++;
                unstickTimer = 0.4f;
                if (pathIndex < path.Count && path[pathIndex] != Walkable(Cell(pos)))
                    blocked.Add(path[pathIndex]);
            }
            progressPos = pos;
            progressTimer = 0f;
        }
    }

    bool BotWalkable(int x, int y) => map.IsWalkable(x, y) && !blocked.Contains(new Vector2Int(x, y));

    void ScanBlocked()
    {
        blocked.Clear();
        var filter = new ContactFilter2D { useTriggers = false };
        var hits = new List<Collider2D>();
        var playerCols = player.GetComponentsInChildren<Collider2D>();
        var wallCols = map.wallTilemap != null ? map.wallTilemap.GetComponentsInChildren<Collider2D>() : new Collider2D[0];

        for (int x = 0; x < map.width; x++)
            for (int y = 0; y < map.height; y++)
            {
                if (!map.IsWalkable(x, y)) continue;
                hits.Clear();
                Physics2D.OverlapBox(map.CellToWorld(new Vector2Int(x, y)), new Vector2(0.7f, 0.7f), 0f, filter, hits);
                foreach (var h in hits)
                {
                    if (System.Array.IndexOf(playerCols, h) >= 0) continue;
                    if (System.Array.IndexOf(wallCols, h) >= 0) continue;
                    blocked.Add(new Vector2Int(x, y));
                    break;
                }
            }
        repathTimer = 0f;
    }

    void OnDrawGizmos()
    {
        if (!Application.isPlaying || map == null || map.Grid == null || player == null) return;
        Vector3 Lift(Vector3 p) => new Vector3(p.x, p.y, -6f);

        Gizmos.color = Color.yellow;
        Vector3 prev = Lift(player.transform.position);
        for (int i = pathIndex; i < path.Count; i++)
        {
            Vector3 p = Lift(map.CellToWorld(path[i]));
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
        if (pathIndex < path.Count)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(Lift(map.CellToWorld(path[pathIndex])), Vector3.one * 0.9f);
        }

        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.8f);
        foreach (var c in blocked) Gizmos.DrawWireCube(Lift(map.CellToWorld(c)), Vector3.one * 0.8f);

        var col = player.GetComponent<CircleCollider2D>();
        if (col != null)
        {
            float r = col.radius * Mathf.Max(player.transform.lossyScale.x, player.transform.lossyScale.y);
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(Lift(player.transform.position), r);
        }
    }

    void Stop() { player.botMove = Vector2.zero; player.botSprint = false; }

    Vector2Int Cell(Vector3 world) => map.WorldToCell(world);

    Vector2Int Walkable(Vector2Int c)
    {
        if (BotWalkable(c.x, c.y)) return c;
        for (int r = 1; r <= 3; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                {
                    var n = new Vector2Int(c.x + dx, c.y + dy);
                    if (BotWalkable(n.x, n.y)) return n;
                }
        return c;
    }

    IEnumerator NextGame(string loggedOutcome)
    {
        switching = true;
        Stop();
        if (loggedOutcome != null && logger != null) logger.EndLevelExternally(loggedOutcome);
        yield return new WaitForSecondsRealtime(0.3f);

        runIndex++;
        if (runIndex >= TotalRuns)
        {
            finished = true;
            Time.timeScale = 1f;
            AudioListener.volume = 1f;
            player.botControlled = false;
            Debug.Log($"[Bot] Batch finished: {TotalRuns} games. Results are in playtests.csv.");
            yield break;
        }

        if (CurrentDifficulty != DifficultyMenu.Current) DifficultyMenu.HasChosen = false;
        gameManager.Restart();
    }
}