using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public enum TileType { Wall, Floor }

public class MapGenerator : MonoBehaviour
{
    [Header("Map Size")]
    public int width = 60;
    public int height = 40;

    [Header("Seed")]
    public bool useRandomSeed = true;
    public int seed = 12345;

    [Header("Cellular Automata")]
    [Range(30, 60)] public int initialWallPercent = 45;
    [Range(0, 10)] public int smoothingIterations = 5;
    [Tooltip("Reject maps where less than this fraction of tiles is walkable.")]
    [Range(0.2f, 0.8f)] public float minFloorRatio = 0.4f;

    [Header("Points of Interest (distances are in path steps)")]
    public int caveCount = 3;
    public int minCaveSpacing = 8;
    public int minLairDistance = 20;          
    public int minSwordDistance = 25;         
    public int minSwordToLairDistance = 10;   
    public int hidingSpotCount = 8;
    public int maxGenerationAttempts = 50;

    [Header("Tilemaps & Tiles")]
    public Tilemap groundTilemap;
    public Tilemap wallTilemap;
    public TileBase floorTile;
    public TileBase wallTile;

    [Header("Prefabs")]
    public GameObject housePrefab;
    public GameObject cavePrefab;
    public GameObject swordPrefab;
    public GameObject hidingSpotPrefab;

    [Header("Depth")]
    [Tooltip("Z position of spawned house / caves / sword / bushes. A 3D character model sticks " +
             "out towards the camera and writes depth, which hides sprites behind it regardless of " +
             "Order in Layer. Placing props closer to the camera than the model's head fixes that. " +
             "The camera is orthographic, so this doesn't change how anything looks or collides.")]
    public float propDepth = -3f;

    [Header("Actors (positioned after generation)")]
    public Transform player;
    public Transform enemy;

    public TileType[,] Grid { get; private set; }
    public GridPathfinder Pathfinder { get; private set; }
    public Vector2Int PlayerSpawn { get; private set; }
    public Vector2Int HouseCell { get; private set; }
    public Vector2Int SwordCell { get; private set; }
    public List<Vector2Int> CaveCells { get; } = new List<Vector2Int>();
    public List<Vector2Int> HidingSpots { get; } = new List<Vector2Int>();
    public int CurrentSeed { get; private set; }
    public int AttemptsUsed { get; private set; }

    public event Action OnMapGenerated;

    System.Random rng;
    Transform spawnedRoot;
    int[,] distFromSpawn;

    static readonly Vector2Int[] FourDirs =
    {
        Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right
    };

    public GameObject SpawnedHouse { get; private set; }
    public GameObject SpawnedSword { get; private set; }

    [HideInInspector] public int seedOffset;

    void Awake()
    {
        if (FindAnyObjectByType<LevelManager>() != null) return;
        Generate();
    }

    [ContextMenu("Regenerate")]
    public void Generate()
    {
        int baseSeed = useRandomSeed ? Environment.TickCount : seed + seedOffset;

        for (int attempt = 0; attempt < maxGenerationAttempts; attempt++)
        {
            CurrentSeed = baseSeed + attempt;
            rng = new System.Random(CurrentSeed);

            RandomFill();
            for (int i = 0; i < smoothingIterations; i++) Smooth();

            int floorCount = KeepLargestRegion();
            if (floorCount < width * height * minFloorRatio) continue;   
            if (!PlacePointsOfInterest()) continue;                      

            AttemptsUsed = attempt + 1;
            Pathfinder = new GridPathfinder(width, height, IsWalkable);
            Render();
            SpawnObjects();
            PlaceActors();

            Debug.Log($"[MapGenerator] Map generated. Seed {CurrentSeed} " +
                      $"(attempt {AttemptsUsed}), {floorCount} walkable tiles.");
            OnMapGenerated?.Invoke();
            return;
        }

        Debug.LogError("[MapGenerator] Could not generate a valid map. " +
                       "Try lowering the distance rules or the wall percentage.");
    }

    void RandomFill()
    {
        Grid = new TileType[width, height];
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
            {
                Grid[x, y] = IsBorder(x, y) || rng.Next(100) < initialWallPercent
                    ? TileType.Wall
                    : TileType.Floor;
            }
    }

    void Smooth()
    {
        var next = new TileType[width, height];
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
            {
                if (IsBorder(x, y)) { next[x, y] = TileType.Wall; continue; }

                int walls = CountWallNeighbours(x, y);
                if (walls > 4) next[x, y] = TileType.Wall;
                else if (walls < 4) next[x, y] = TileType.Floor;
                else next[x, y] = Grid[x, y];
            }
        Grid = next;
    }

    int CountWallNeighbours(int cx, int cy)
    {
        int count = 0;
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                int nx = cx + dx, ny = cy + dy;
                if (!InBounds(nx, ny) || Grid[nx, ny] == TileType.Wall) count++;
            }
        return count;
    }

    int KeepLargestRegion()
    {
        var visited = new bool[width, height];
        var largest = new List<Vector2Int>();

        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
            {
                if (Grid[x, y] != TileType.Floor || visited[x, y]) continue;
                var region = FloodFill(new Vector2Int(x, y), visited);
                if (region.Count > largest.Count) largest = region;
            }

        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                Grid[x, y] = TileType.Wall;

        foreach (var c in largest) Grid[c.x, c.y] = TileType.Floor;
        return largest.Count;
    }

    List<Vector2Int> FloodFill(Vector2Int start, bool[,] visited)
    {
        var region = new List<Vector2Int>();
        var queue = new Queue<Vector2Int>();
        queue.Enqueue(start);
        visited[start.x, start.y] = true;

        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            region.Add(c);
            foreach (var d in FourDirs)
            {
                var n = c + d;
                if (!IsWalkable(n) || visited[n.x, n.y]) continue;
                visited[n.x, n.y] = true;
                queue.Enqueue(n);
            }
        }
        return region;
    }

    bool PlacePointsOfInterest()
    {
        CaveCells.Clear();
        HidingSpots.Clear();

        var floors = AllFloorCells();
        PlayerSpawn = floors[rng.Next(floors.Count)];
        distFromSpawn = BreadthFirstDistances(PlayerSpawn);

        var houseCandidates = floors.FindAll(c => distFromSpawn[c.x, c.y] >= minLairDistance);
        Shuffle(houseCandidates);
        bool housePlaced = false;
        for (int i = 0; i < houseCandidates.Count && i < 20; i++)
        {
            var candidate = houseCandidates[i];
            var playerDist = BreadthFirstDistances(PlayerSpawn, candidate);
            if (CountUnreachable(floors, playerDist, candidate) > 0) continue;

            HouseCell = candidate;
            distFromSpawn = playerDist;   
            housePlaced = true;
            break;
        }
        if (!housePlaced) return false;
        var distFromHouse = BreadthFirstDistances(HouseCell);


        Shuffle(floors);
        foreach (var c in floors)
        {
            if (CaveCells.Count >= caveCount) break;
            if (distFromSpawn[c.x, c.y] < minCaveSpacing) continue;
            if (distFromHouse[c.x, c.y] < minCaveSpacing) continue;
            if (CaveCells.Exists(o => Manhattan(o, c) < minCaveSpacing)) continue;
            CaveCells.Add(c);
        }
        if (CaveCells.Count < caveCount) return false;

        var swordCaves = CaveCells.FindAll(c =>
            distFromSpawn[c.x, c.y] >= minSwordDistance &&
            distFromHouse[c.x, c.y] >= minSwordToLairDistance);
        if (swordCaves.Count == 0) return false;
        SwordCell = swordCaves[rng.Next(swordCaves.Count)];

        if (!HouseHasReachableDoorstep() || !IsReachable(SwordCell)) return false;
        if (CaveCells.Exists(c => !IsReachable(c))) return false;

        foreach (var c in floors)
        {
            if (HidingSpots.Count >= hidingSpotCount) break;
            if (distFromSpawn[c.x, c.y] < 4) continue;
            if (c == HouseCell || CaveCells.Contains(c)) continue;
            if (HidingSpots.Exists(o => Manhattan(o, c) < 5)) continue;
            HidingSpots.Add(c);
        }

        return true;
    }

    int[,] BreadthFirstDistances(Vector2Int origin, Vector2Int? blocked = null)
    {
        var dist = new int[width, height];
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                dist[x, y] = -1;

        var queue = new Queue<Vector2Int>();
        dist[origin.x, origin.y] = 0;
        queue.Enqueue(origin);

        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            foreach (var d in FourDirs)
            {
                var n = c + d;
                if (!IsWalkable(n) || dist[n.x, n.y] != -1) continue;
                if (blocked.HasValue && n == blocked.Value) continue;
                dist[n.x, n.y] = dist[c.x, c.y] + 1;
                queue.Enqueue(n);
            }
        }
        return dist;
    }

    static int CountUnreachable(List<Vector2Int> floors, int[,] dist, Vector2Int except)
    {
        int count = 0;
        foreach (var c in floors)
            if (c != except && dist[c.x, c.y] < 0) count++;
        return count;
    }

    bool HouseHasReachableDoorstep()
    {
        foreach (var d in FourDirs)
        {
            var n = HouseCell + d;
            if (IsWalkable(n) && IsReachable(n)) return true;
        }
        return false;
    }

    bool IsReachable(Vector2Int c) => distFromSpawn[c.x, c.y] >= 0;

    void Render()
    {
        groundTilemap.ClearAllTiles();
        wallTilemap.ClearAllTiles();

        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
            {
                var pos = new Vector3Int(x, y, 0);
                groundTilemap.SetTile(pos, floorTile);
                if (Grid[x, y] == TileType.Wall) wallTilemap.SetTile(pos, wallTile);
            }
    }

    void SpawnObjects()
    {
        if (spawnedRoot != null) Destroy(spawnedRoot.gameObject);
        spawnedRoot = new GameObject("Generated Objects").transform;

        SpawnedHouse = Spawn(housePrefab, HouseCell);
        MakeSolidToPlayer(SpawnedHouse);
        foreach (var c in CaveCells) Spawn(cavePrefab, c);
        SpawnedSword = Spawn(swordPrefab, SwordCell);
        foreach (var c in HidingSpots) Spawn(hidingSpotPrefab, c);
    }

    GameObject Spawn(GameObject prefab, Vector2Int cell)
    {
        if (prefab == null) return null;
        Vector3 pos = CellToWorld(cell);
        pos.z = propDepth;   
        return Instantiate(prefab, pos, Quaternion.identity, spawnedRoot);
    }

    static void MakeSolidToPlayer(GameObject house)
    {
        if (house == null) return;
        var col = house.GetComponent<Collider2D>();
        if (col == null)
        {
            var box = house.AddComponent<BoxCollider2D>();
            box.size = new Vector2(1f / house.transform.lossyScale.x, 1f / house.transform.lossyScale.y);
            col = box;
        }
        col.isTrigger = false;
    }

    void PlaceActors()
    {
        if (player != null) Teleport(player, CellToWorld(PlayerSpawn));
        if (enemy != null) Teleport(enemy, CellToWorld(HouseCell));
    }

    static void Teleport(Transform actor, Vector3 worldPos)
    {
        worldPos.z = actor.position.z;
        var body = actor.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.position = worldPos;
            body.linearVelocity = Vector2.zero;
        }
        actor.position = worldPos;
        Physics2D.SyncTransforms();
    }

    [Header("Stuck check")]
    [Tooltip("Every few seconds, if the player's centre is inside a wall tile, move them to the nearest open tile.")]
    public bool rescueStuckPlayer = true;
    float stuckCheckTimer;

    void Update()
    {
        if (!rescueStuckPlayer || player == null || Grid == null) return;

        stuckCheckTimer -= Time.deltaTime;
        if (stuckCheckTimer > 0f) return;
        stuckCheckTimer = 0.5f;

        var cell = WorldToCell(player.position);
        if (IsWalkable(cell)) return;

        var safe = NearestWalkableCell(cell);
        Debug.LogWarning($"[MapGenerator] Player was inside a wall at {cell}; moved to {safe}.");
        Teleport(player, CellToWorld(safe));
    }

    Vector2Int NearestWalkableCell(Vector2Int from)
    {
        var visited = new HashSet<Vector2Int> { from };
        var queue = new Queue<Vector2Int>();
        queue.Enqueue(from);

        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            if (IsWalkable(c) && c != HouseCell) return c;
            foreach (var d in FourDirs)
            {
                var n = c + d;
                if (!InBounds(n.x, n.y) || !visited.Add(n)) continue;
                queue.Enqueue(n);
            }
        }
        return PlayerSpawn;
    }

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < width && y < height;
    bool IsBorder(int x, int y) => x == 0 || y == 0 || x == width - 1 || y == height - 1;

    public bool IsWalkable(int x, int y) => InBounds(x, y) && Grid[x, y] == TileType.Floor;
    public bool IsWalkable(Vector2Int c) => IsWalkable(c.x, c.y);

    public Vector3 CellToWorld(Vector2Int c) =>
        groundTilemap.GetCellCenterWorld(new Vector3Int(c.x, c.y, 0));

    public Vector2Int WorldToCell(Vector3 world)
    {
        var c = groundTilemap.WorldToCell(world);
        return new Vector2Int(c.x, c.y);
    }

    public bool HasLineOfSight(Vector2Int from, Vector2Int to)
    {
        int x0 = from.x, y0 = from.y, x1 = to.x, y1 = to.y;
        int dx = Mathf.Abs(x1 - x0), dy = -Mathf.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;

        while (true)
        {
            if (!IsWalkable(x0, y0)) return false;
            if (x0 == x1 && y0 == y1) return true;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }

    public Vector2Int RandomWalkableCellNear(Vector2Int centre, int radius)
    {
        for (int i = 0; i < 30; i++)
        {
            var c = new Vector2Int(
                centre.x + UnityEngine.Random.Range(-radius, radius + 1),
                centre.y + UnityEngine.Random.Range(-radius, radius + 1));
            if (IsWalkable(c)) return c;
        }
        return centre;
    }

    List<Vector2Int> AllFloorCells()
    {
        var list = new List<Vector2Int>();
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                if (Grid[x, y] == TileType.Floor) list.Add(new Vector2Int(x, y));
        return list;
    }

    void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    static int Manhattan(Vector2Int a, Vector2Int b) =>
        Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
}