using System;
using System.Collections.Generic;
using UnityEngine;


public enum EnemyState { Patrol, Investigate, Chase, Search, Flee, Hide, Attack }


public class EnemyAI : MonoBehaviour
{
    [Header("References")]
    public MapGenerator map;
    public PlayerController player;
    public Animator animator;


    [Header("Movement speeds (tiles / second)")]
    public float patrolSpeed = 2f;
    public float investigateSpeed = 2.6f;
    public float searchSpeed = 2.6f;
    public float chaseSpeed = 3.6f;
    public float fleeSpeed = 3.8f;

    [Header("Perception")]
    public float visionRange = 7f;
    [Tooltip("A hidden, motionless player is only spotted inside this range.")]
    public float hiddenDetectionRange = 1.5f;
    [Tooltip("Centre-to-centre fallback, used when the enemy has no Collider2D.")]
    public float catchDistance = 0.6f;
    [Tooltip("With a Collider2D on the enemy: how close the collider edges must be (tiles). 0 = touching.")]
    public float contactMargin = 0.05f;


    [Header("Timings")]
    public float repathInterval = 0.4f;
    [Tooltip("Chase re-plans more often than the other states, so it doesn't lag behind a moving player.")]
    public float chaseRepathInterval = 0.2f;


    [Header("Chase")]
    [Tooltip("When it can see the player this close (tiles), it stops following grid cells " +
             "and runs straight at the player's actual position to finish the catch.")]
    public float directChaseRange = 3f;
    public float loseSightTime = 2f;
    public float searchDuration = 8f;
    public float patrolWaitTime = 1.5f;


    [Header("Areas (tiles)")]
    public int patrolRadius = 10;
    public int searchRadius = 5;


    [Header("Flee home")]
    [Tooltip("How close (tiles) a player holding the sword must be, in sight, before the enemy " +
             "panics and flees. Lower = you can sneak up closer. Can't exceed Vision Range.")]
    public float fleeTriggerRange = 4f;
    [Tooltip("Cells closer than this to the player cost extra when planning the route home.")]
    public float dangerRadius = 4f;
    [Tooltip("Extra path cost at the player's own cell (one straight step costs 10).")]
    public int dangerPenalty = 60;


    [Header("Hide in the house")]
    [Tooltip("Minimum seconds spent inside before it considers coming out.")]
    public float minHideTime = 4f;
    [Tooltip("It only comes out if the player is at least this far away (tiles)...")]
    public float emergeDistance = 10f;
    [Tooltip("...and hasn't been seen for this many seconds.")]
    public float emergeUnseenTime = 3f;
    public bool hideSpriteWhileInside = true;


    [Header("Facing")]
    [Tooltip("The object to turn. Leave empty to turn this object (the model is on the root).")]
    public Transform model;
    [Tooltip("How quickly it turns to face where it's going (degrees / second).")]
    public float turnSpeed = 540f;
    [Tooltip("Extra spin if the model faces the wrong way when walking (try 0, 90, 180 or -90).")]
    public float facingOffset = 0f;


    [Header("Debug")]
    public bool logStateChanges = true;
    public bool drawGizmos = true;
    [Tooltip("Gizmos are drawn this far towards the camera, so the ground and 3D models can't hide them.")]
    public float gizmoZ = -6f;


    public EnemyState CurrentState { get; private set; } = EnemyState.Patrol;
    public IReadOnlyList<Vector2Int> CurrentPath => path;
    public bool CanSeePlayerNow { get; private set; }
    public int PathIndex => pathIndex;
    public bool IsDirectChasing => directChase;

    public event Action<EnemyState, EnemyState> OnStateChanged;
    public event Action<bool> OnCaughtPlayer;


    static readonly int EnemySpeedHash = Animator.StringToHash("EnemySpeed");


    List<Vector2Int> path = new List<Vector2Int>();
    int pathIndex;
    Vector2Int lastKnownPlayerCell;
    Vector2Int investigateCell;
    Vector3 lastPosition;
    float timeSinceSeenPlayer = float.MaxValue;
    float stateTimer, repathTimer, waitTimer;
    bool initialised;
    bool directChase;
    SpriteRenderer spriteRenderer;
    Quaternion baseRotation;
    float facingAngle;
    Collider2D bodyCollider, playerCollider;


    Vector2Int EnemyCell => map.WorldToCell(transform.position);
    Vector2Int PlayerCell => map.WorldToCell(player.transform.position);
    float DistanceToPlayer => Vector2.Distance(transform.position, player.transform.position);
    bool PathFinished => pathIndex >= path.Count;


    void OnEnable() { NoiseSystem.OnNoise += HandleNoise; }
    void OnDisable() { NoiseSystem.OnNoise -= HandleNoise; }


    void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        bodyCollider = GetComponent<Collider2D>();
        if (animator == null) animator = GetComponent<Animator>();
        if (player != null) playerCollider = player.GetComponent<Collider2D>();

        if (model == null) model = transform;
        baseRotation = model.rotation;
    }


    bool IsTouchingPlayer()
    {
        if (bodyCollider != null && playerCollider != null &&
            bodyCollider.enabled && playerCollider.enabled)
        {
            var d = Physics2D.Distance(bodyCollider, playerCollider);
            if (d.isValid && d.distance <= contactMargin) return true;
        }
        return DistanceToPlayer <= catchDistance;
    }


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
        lastPosition = transform.position;
        SetVisible(true);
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


        stateTimer += Time.deltaTime;


        if (CurrentState == EnemyState.Hide)
        {
            UpdateHide();
            return;
        }


        if (IsTouchingPlayer()) { ChangeState(EnemyState.Attack); return; }
        if (CanSeePlayerNow)
        {
            if (!player.HasSword)
            {
                if (CurrentState != EnemyState.Chase) ChangeState(EnemyState.Chase);
            }
            else if (CurrentState == EnemyState.Flee || DistanceToPlayer <= fleeTriggerRange)
            {
                if (CurrentState != EnemyState.Flee) ChangeState(EnemyState.Flee);
            }
        }


        switch (CurrentState)
        {
            case EnemyState.Patrol: UpdatePatrol(); break;
            case EnemyState.Investigate: UpdateInvestigate(); break;
            case EnemyState.Chase: UpdateChase(); break;
            case EnemyState.Search: UpdateSearch(); break;
            case EnemyState.Flee: UpdateFlee(); break;
        }
        if (CurrentState == EnemyState.Hide) return;


        if (CurrentState == EnemyState.Chase && directChase) MoveStraightAtPlayer(chaseSpeed);
        else FollowPath(CurrentSpeed());
    }


    void LateUpdate()
    {
        if (!initialised) return;


        Vector3 delta = transform.position - lastPosition;
        float actualSpeed = Time.deltaTime > 0f ? delta.magnitude / Time.deltaTime : 0f;
        lastPosition = transform.position;


        UpdateFacing(delta);


        if (animator == null) return;
        float maxSpeed = Mathf.Max(fleeSpeed, 0.001f);
        float normalizedSpeed = Mathf.Clamp01(actualSpeed / maxSpeed);


        animator.SetFloat(EnemySpeedHash, normalizedSpeed);
    }


    void UpdateFacing(Vector3 moveDelta)
    {
        if (CurrentState == EnemyState.Hide || CurrentState == EnemyState.Attack) return;

        Vector2 dir = (CurrentState == EnemyState.Chase && CanSeePlayerNow)
            ? (Vector2)(player.transform.position - transform.position)
            : (Vector2)moveDelta;
        if (dir.sqrMagnitude < 0.000001f) return;

        float target = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f + facingOffset;
        facingAngle = Mathf.MoveTowardsAngle(facingAngle, target, turnSpeed * Time.deltaTime);
        model.rotation = Quaternion.Euler(0f, 0f, facingAngle) * baseRotation;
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

        directChase = CanSeePlayerNow && DistanceToPlayer <= directChaseRange &&
                      StraightLineClear(transform.position, player.transform.position);
        if (directChase)
        {
            ClearPath();
            return;
        }


        repathTimer -= Time.deltaTime;
        if (repathTimer <= 0f || PathFinished)
        {
            repathTimer = chaseRepathInterval;
            SetDestination(CanSeePlayerNow ? PlayerCell : lastKnownPlayerCell);
        }
    }


    [Tooltip("Half the enemy's width in tiles, used to check a straight run won't clip a wall.")]
    public float bodyRadius = 0.35f;

    bool StraightLineClear(Vector2 from, Vector2 to)
    {
        Vector2 dir = to - from;
        float length = dir.magnitude;
        if (length < 0.001f) return true;
        dir /= length;
        Vector2 side = new Vector2(-dir.y, dir.x) * bodyRadius;

        for (float t = 0f; t <= length; t += 0.2f)
        {
            Vector2 p = from + dir * t;
            if (!map.IsWalkable(map.WorldToCell(p)) ||
                !map.IsWalkable(map.WorldToCell(p + side)) ||
                !map.IsWalkable(map.WorldToCell(p - side)))
                return false;
        }
        return true;
    }

    Vector2Int NearestWalkable(Vector2Int cell)
    {
        if (map.IsWalkable(cell)) return cell;
        for (int r = 1; r <= 3; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                {
                    if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;   
                    var c = new Vector2Int(cell.x + dx, cell.y + dy);
                    if (map.IsWalkable(c)) return c;
                }
        return cell;
    }

    void MoveStraightAtPlayer(float speed)
    {
        Vector3 target = player.transform.position;
        target.z = transform.position.z;
        transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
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


        if (EnemyCell == map.HouseCell && PathFinished)
        {
            ChangeState(EnemyState.Hide);
            return;
        }


        repathTimer -= Time.deltaTime;
        if (repathTimer <= 0f)
        {
            repathTimer = repathInterval;
            SetDestination(map.HouseCell, DangerCost);
        }
    }


    void UpdateHide()
    {
        if (stateTimer < minHideTime) return;
        if (CanSeePlayerNow) return;
        if (timeSinceSeenPlayer < emergeUnseenTime) return;
        if (DistanceToPlayer < emergeDistance) return;


        ChangeState(EnemyState.Patrol);
    }


    int DangerCost(Vector2Int cell)
    {
        float d = Vector2Int.Distance(cell, PlayerCell);
        if (d >= dangerRadius) return 0;
        return Mathf.RoundToInt((1f - d / dangerRadius) * dangerPenalty);
    }


    void ChangeState(EnemyState newState)
    {
        var old = CurrentState;
        if (old == newState) return;


        if (old == EnemyState.Hide) SetVisible(true);


        CurrentState = newState;
        if (logStateChanges) Debug.Log($"[EnemyAI] {old} -> {newState}");
        EnterState(newState);
        OnStateChanged?.Invoke(old, newState);
    }


    void EnterState(EnemyState state)
    {
        stateTimer = 0f;
        repathTimer = 0f;
        directChase = false;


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
            case EnemyState.Flee:
                SetDestination(map.HouseCell, DangerCost);
                break;
            case EnemyState.Hide:
                ClearPath();
                transform.position = map.CellToWorld(map.HouseCell);
                lastPosition = transform.position;
                if (hideSpriteWhileInside) SetVisible(false);
                break;
            case EnemyState.Attack:
                ClearPath();
                bool playerWins = player.HasSword;
                if (!playerWins) player.canMove = false;
                OnCaughtPlayer?.Invoke(playerWins);
                break;
        }
    }


    void SetVisible(bool visible)
    {
        if (spriteRenderer != null) spriteRenderer.enabled = visible;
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


    void SetDestination(Vector2Int cell, Func<Vector2Int, int> extraCost = null)
    {
        Vector2Int start = NearestWalkable(EnemyCell);
        Vector2Int goal = NearestWalkable(cell);

        path = map.Pathfinder.FindPath(start, goal, extraCost) ?? new List<Vector2Int>();
        if (start != EnemyCell) path.Insert(0, start);   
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
            case EnemyState.Chase: return chaseSpeed;
            case EnemyState.Search: return searchSpeed;
            case EnemyState.Flee: return fleeSpeed;
            default: return patrolSpeed;
        }
    }


    void OnDrawGizmos()
    {
        if (!drawGizmos || map == null || map.Grid == null) return;

        Vector3 Lift(Vector3 p) => new Vector3(p.x, p.y, gizmoZ);
        Vector3 me = Lift(transform.position);

        Gizmos.color = StateColour(CurrentState);
        Gizmos.DrawWireSphere(me, visionRange);
        Gizmos.DrawSphere(me + Vector3.up * 0.8f, 0.2f);

        if (player != null && player.HasSword)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(me, fleeTriggerRange);
        }

        Gizmos.color = Color.white;
        Vector3 prev = me;
        for (int i = pathIndex; i < path.Count; i++)
        {
            Vector3 p = Lift(map.CellToWorld(path[i]));
            Gizmos.DrawLine(prev, p);
            prev = p;
        }

        if (directChase && player != null)
            Gizmos.DrawLine(me, Lift(player.transform.position));

        if (CurrentState == EnemyState.Flee && player != null)
        {
            Gizmos.color = new Color(1f, 0f, 0f, 0.35f);
            Gizmos.DrawWireSphere(Lift(player.transform.position), dangerRadius);
        }

#if UNITY_EDITOR
        UnityEditor.Handles.Label(me + Vector3.up * 0.8f, CurrentState.ToString());
#endif
    }


    public static Color StateColour(EnemyState s)
    {
        switch (s)
        {
            case EnemyState.Patrol: return Color.green;
            case EnemyState.Investigate: return Color.yellow;
            case EnemyState.Chase: return Color.red;
            case EnemyState.Search: return new Color(1f, 0.5f, 0f);
            case EnemyState.Flee: return Color.cyan;
            case EnemyState.Hide: return Color.grey;
            default: return Color.magenta;
        }
    }
}