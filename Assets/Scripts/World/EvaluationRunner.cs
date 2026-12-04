using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;
using Debug = UnityEngine.Debug;

public class EvaluationRunner : MonoBehaviour
{
    public MapGenerator map;
    public int mapsToGenerate = 1000;
    public int firstSeed = 1;
    public int searchesPerMap = 20;

    bool running;

    [ContextMenu("Run Map Evaluation")]
    public void RunEvaluation()
    {
        if (!Application.isPlaying) { Debug.LogWarning("[Evaluation] Enter Play mode first."); return; }
        if (running) return;
        if (map == null) map = FindAnyObjectByType<MapGenerator>();
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        running = true;
        float oldTimeScale = Time.timeScale;
        Time.timeScale = 0f;   

        bool oldRandom = map.useRandomSeed;
        int oldSeed = map.seed, oldOffset = map.seedOffset;
        map.useRandomSeed = false;
        map.seedOffset = 0;

        string difficulty = DifficultyMenu.HasChosen ? DifficultyMenu.Current.ToString() : "Normal";
        var csv = new StringBuilder("seed,success,attempts,relaxed,floor_percent,path_spawn_to_sword,path_spawn_to_house,generation_ms,astar_mean_ms,astar_mean_nodes\n");

        int ok = 0, relaxed = 0;
        double sumAttempts = 0, sumFloor = 0, sumSword = 0, sumHouse = 0, sumGen = 0, sumAstarMs = 0, sumNodes = 0;
        var watch = new Stopwatch();
        var rng = new System.Random(firstSeed);

        for (int i = 0; i < mapsToGenerate; i++)
        {
            map.seed = firstSeed + i * 7919;   

            watch.Restart();
            map.Generate();
            watch.Stop();
            double genMs = watch.Elapsed.TotalMilliseconds;

            if (map.Grid == null)
            {
                csv.AppendLine($"{map.seed},0,,,,,,{genMs:F2},,");
                yield return null;
                continue;
            }

            ok++;
            bool wasRelaxed = map.AttemptsUsed > map.maxGenerationAttempts;
            if (wasRelaxed) relaxed++;

            int floor = 0;
            for (int x = 0; x < map.width; x++)
                for (int y = 0; y < map.height; y++)
                    if (map.Grid[x, y] == TileType.Floor) floor++;
            double floorPct = 100.0 * floor / (map.width * map.height);

            int toSword = map.Pathfinder.FindPath(map.PlayerSpawn, map.SwordCell)?.Count ?? -1;
            int toHouse = PathToHouse();

            double astarMs = 0, nodes = 0; int done = 0;
            for (int s = 0; s < searchesPerMap; s++)
            {
                var a = RandomFloor(rng); var b = RandomFloor(rng);
                watch.Restart();
                map.Pathfinder.FindPath(a, b);
                watch.Stop();
                astarMs += watch.Elapsed.TotalMilliseconds;
                nodes += map.Pathfinder.LastNodesExpanded;
                done++;
            }
            if (done > 0) { astarMs /= done; nodes /= done; }

            sumAttempts += map.AttemptsUsed; sumFloor += floorPct; sumSword += toSword;
            sumHouse += toHouse; sumGen += genMs; sumAstarMs += astarMs; sumNodes += nodes;

            csv.AppendLine($"{map.seed},1,{map.AttemptsUsed},{(wasRelaxed ? 1 : 0)},{floorPct:F1},{toSword},{toHouse},{genMs:F2},{astarMs:F4},{nodes:F1}");
            yield return null;   
        }

        map.useRandomSeed = oldRandom; map.seed = oldSeed; map.seedOffset = oldOffset;
        Time.timeScale = oldTimeScale;

        string path = Path.Combine(Application.persistentDataPath,
            $"map_eval_{difficulty}_{System.DateTime.Now:yyyyMMdd_HHmmss}.csv");
        File.WriteAllText(path, csv.ToString());

        int n = Mathf.Max(1, ok);
        string summary = $"[Evaluation] {System.DateTime.Now:yyyy-MM-dd HH:mm} {difficulty}: {ok}/{mapsToGenerate} maps OK, " +
                  $"{relaxed} needed relaxed rules. Mean attempts {sumAttempts / n:F2}, floor {sumFloor / n:F1}%, " +
                  $"spawn→sword {sumSword / n:F1} tiles, spawn→house {sumHouse / n:F1} tiles, " +
                  $"generation {sumGen / n:F2} ms, A* {sumAstarMs / n:F4} ms / {sumNodes / n:F0} nodes. CSV: {path}";
        Debug.Log(summary);

        File.AppendAllText(Path.Combine(Application.persistentDataPath, "map_eval_summaries.txt"), summary + "\n");
        running = false;
    }

    int PathToHouse()
    {
        int best = int.MaxValue;
        foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
        {
            var c = map.HouseCell + d;
            if (!map.IsWalkable(c)) continue;
            var p = map.Pathfinder.FindPath(map.PlayerSpawn, c);
            if (p != null && p.Count < best) best = p.Count;
        }
        return best == int.MaxValue ? -1 : best;
    }

    Vector2Int RandomFloor(System.Random rng)
    {
        for (int i = 0; i < 200; i++)
        {
            var c = new Vector2Int(rng.Next(map.width), rng.Next(map.height));
            if (map.IsWalkable(c)) return c;
        }
        return map.PlayerSpawn;
    }
}