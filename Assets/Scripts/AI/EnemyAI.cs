using System;
using System.Collections.Generic;
using UnityEngine;

public enum EnemyState { Patrol, Investigate, Chase, Search, Flee, Attack }

public class EnemyAI : MonoBehaviour
{
    [Header("References")]
    public MapGenerator map;
    public PlayerController player;

    [Header("Movement speeds (tiles / second)")]
    public float patrolSpeed = 2f;
    public float investigateSpeed = 2.6f;
    public float chaseSpeed = 3.6f;
    public float searchSpeed = 2.6f;
    public float fleeSpeed = 3.8f;

    [Header("Perception")]
    public float visionRange = 7f;
    [Tooltip("A hidden, motionless player is only spotted inside this range.")]
    public float hiddenDetectionRange = 1.5f;
    public float catchDistance = 0.6f;

    [Header("Timings")]
    public float repathInterval = 0.4f;
    public float loseSightTime = 2f;
    public float searchDuration = 8f;
    public float patrolWaitTime = 1.5f;

    [Header("Areas (tiles)")]
    public int patrolRadius = 10;
    public int searchRadius = 5;
    public int fleeSampleRadius = 12;
    public float fleeCalmDistance = 12f;

    [Header("Debug")]
    public bool logStateChanges = true;
    public bool drawGizmos = true;

    public EnemyState CurrentState { get; private set; } = EnemyState.Patrol;
    public IReadOnlyList<Vector2Int> CurrentPath => path;
    public bool CanSeePlayerNow { get; private set; }

    public event Action<EnemyState, EnemyState> OnStateChanged;
    public event Action<bool> OnCaughtPlayer;

    List<Vector2Int> path = new List<Vector2Int>();
    int pathIndex;
    Vector2Int lastKnownPlayerCell;
    Vector2Int investigateCell;
    float timeSinceSeenPlayer = float.MaxValue;
    float stateTimer, repathTimer, waitTimer;
    bool initialised;

    Vector2Int EnemyCell => map.WorldToCell(transform.position);
    Vector2Int PlayerCell => map.WorldToCell(player.transform.position);
    float DistanceToPlayer => Vector2.Distance(transform.position, player.transform.position);
    bool PathFinished => pathIndex >= path.Count;

    void OnEnable()  { NoiseSystem.OnNoise += HandleNoise; }
    void OnDisable() { NoiseSystem.OnNoise -= HandleNoise; }

    void Start()
    {
        map.OnMapGenerated += Init;            
        if (map.Grid != null) Init();          
    }

    void OnDestroy()
    {
        if (map != null) map.OnMapGenerated -= Init;
    }

    void Init()
    {
        initialised = true;
        timeSinceSeenPlayer = float.MaxValue;
        CurrentState = EnemyState.Patrol;
        EnterState(EnemyState.Patrol);
    }

    void Update()
    {
        if (!initialised || CurrentState == EnemyState.Attack) return;

        CanSeePlayerNow = CanSeePlayer();
        if (CanSeePlayerNow)
        {
            lastKnownPlayerCell = PlayerCell;
            timeSinceSeenPlayer = 0f;
        }
        else
        {
            timeSinceSeenPlayer += Time.deltaTime;
        }

        if (DistanceToPlayer <= catchDistance) { ChangeState(EnemyState.Attack); return; }
        if (CanSeePlayerNow)
        {
            var wanted = player.HasSword ? EnemyState.Flee : EnemyState.Chase;
            if (CurrentState != wanted) ChangeState(wanted);
        }

        stateTimer += Time.deltaTime;
        switch (CurrentState)
        {
            case EnemyState.Patrol:      UpdatePatrol();      break;
            case EnemyState.Investigate: UpdateInvestigate(); break;
            case EnemyState.Chase:       UpdateChase();       break;
            case EnemyState.Search:      UpdateSearch();      break;
            case EnemyState.Flee:        UpdateFlee();        break;
        }

        FollowPath(CurrentSpeed());
    }

    void UpdatePatrol()
    {
        if (!PathFinished) return;
        waitTimer += Time.deltaTime;
        if (waitTimer < patrolWaitTime) return;

        waitTimer = 0f;
        SetDestination(map.RandomWalkableCellNear(map.HouseCell, patrolRadius));
    }

    void UpdateInvestigate()
    {
        if (PathFinished) ChangeState(EnemyState.Search);   
    }

    void UpdateChase()
    {
        if (timeSinceSeenPlayer > loseSightTime) { ChangeState(EnemyState.Search); return; }

        repathTimer -= Time.deltaTime;
        if (repathTimer <= 0f)
        {
            repathTimer = repathInterval;
            SetDestination(lastKnownPlayerCell);
        }
    }

    void UpdateSearch()
    {
        if (stateTimer > searchDuration) { ChangeState(EnemyState.Patrol); return; }
        if (PathFinished)
            SetDestination(map.RandomWalkableCellNear(lastKnownPlayerCell, searchRadius));
    }

    void UpdateFlee()
    {
        if (!player.HasSword) { ChangeState(EnemyState.Chase); return; }

        if (DistanceToPlayer > fleeCalmDistance && timeSinceSeenPlayer > loseSightTime)
        {
            ChangeState(EnemyState.Patrol);
            return;
        }

        repathTimer -= Time.deltaTime;
        if (repathTimer <= 0f)
        {
            repathTimer = repathInterval;
            SetDestination(FindFleeCell());
        }
    }

    Vector2Int FindFleeCell()
    {
        var me = EnemyCell;
        var threat = PlayerCell;
        float currentDist = Vector2Int.Distance(me, threat);

        Vector2Int best = me;
        float bestScore = currentDist;
        for (int i = 0; i < 25; i++)
        {
            var c = map.RandomWalkableCellNear(me, fleeSampleRadius);
            float score = Vector2Int.Distance(c, threat);
            if (score > bestScore) { bestScore = score; best = c; }
        }
        return best;
    }

    void ChangeState(EnemyState newState)
    {
        var old = CurrentState;
        if (old == newState) return;

        CurrentState = newState;
        if (logStateChanges) Debug.Log($"[EnemyAI] {old} -> {newState}");
        EnterState(newState);
        OnStateChanged?.Invoke(old, newState);
    }

    void EnterState(EnemyState state)
    {
        stateTimer = 0f;
        repathTimer = 0f;   

        switch (state)
        {
            case EnemyState.Patrol:
                ClearPath();
                waitTimer = patrolWaitTime;   
                break;
            case EnemyState.Investigate:
                SetDestination(investigateCell);
                break;
            case EnemyState.Search:
                SetDestination(lastKnownPlayerCell);
                break;
            case EnemyState.Attack:
                ClearPath();
                bool playerWins = player.HasSword;
                player.canMove = false;
                Debug.Log(playerWins
                    ? "[EnemyAI] The player struck with the legendary sword - VICTORY"
                    : "[EnemyAI] The player was caught with only a dagger - DEFEAT");
                OnCaughtPlayer?.Invoke(playerWins);
                break;
        }
    }

    bool CanSeePlayer()
    {
        float d = DistanceToPlayer;
        if (d > visionRange) return false;
        if (player.IsHidden && d > hiddenDetectionRange) return false;
        return map.HasLineOfSight(EnemyCell, PlayerCell);
    }

    void HandleNoise(Vector2 position, float radius)
    {
        if (!initialised) return;
        if (Vector2.Distance(transform.position, position) > radius) return;

        var cell = map.WorldToCell(position);
        switch (CurrentState)
        {
            case EnemyState.Patrol:
            case EnemyState.Search:
                investigateCell = cell;
                ChangeState(EnemyState.Investigate);
                break;
            case EnemyState.Investigate:
                investigateCell = cell;            
                SetDestination(investigateCell);
                break;
            case EnemyState.Chase:
                lastKnownPlayerCell = cell;        
                break;
        }
    }

    void SetDestination(Vector2Int cell)
    {
        path = map.Pathfinder.FindPath(EnemyCell, cell) ?? new List<Vector2Int>();
        pathIndex = 0;
    }

    void ClearPath()
    {
        path.Clear();
        pathIndex = 0;
    }

    void FollowPath(float speed)
    {
        if (PathFinished) return;

        Vector3 target = map.CellToWorld(path[pathIndex]);
        transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
        if ((transform.position - target).sqrMagnitude < 0.0025f) pathIndex++;
    }

    float CurrentSpeed()
    {
        switch (CurrentState)
        {
            case EnemyState.Investigate: return investigateSpeed;
            case EnemyState.Chase:       return chaseSpeed;
            case EnemyState.Search:      return searchSpeed;
            case EnemyState.Flee:        return fleeSpeed;
            default:                     return patrolSpeed;
        }
    }

    void OnDrawGizmos()
    {
        if (!drawGizmos || map == null || map.Grid == null) return;

        Gizmos.color = StateColour(CurrentState);
        Gizmos.DrawWireSphere(transform.position, visionRange);

        Vector3 prev = transform.position;
        for (int i = pathIndex; i < path.Count; i++)
        {
            Vector3 p = map.CellToWorld(path[i]);
            Gizmos.DrawLine(prev, p);
            prev = p;
        }

#if UNITY_EDITOR
        UnityEditor.Handles.Label(transform.position + Vector3.up * 0.8f, CurrentState.ToString());
#endif
    }

    public static Color StateColour(EnemyState s)
    {
        switch (s)
        {
            case EnemyState.Patrol:      return Color.green;
            case EnemyState.Investigate: return Color.yellow;
            case EnemyState.Chase:       return Color.red;
            case EnemyState.Search:      return new Color(1f, 0.5f, 0f);
            case EnemyState.Flee:        return Color.cyan;
            default:                     return Color.magenta;
        }
    }
}
