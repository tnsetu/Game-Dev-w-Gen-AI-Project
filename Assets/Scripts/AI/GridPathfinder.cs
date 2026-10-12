using System;
using System.Collections.Generic;
using UnityEngine;

public class GridPathfinder
{
    const int StraightCost = 10;
    const int DiagonalCost = 14;

    static readonly Vector2Int[] Directions =
    {
        new Vector2Int(1, 0), new Vector2Int(-1, 0),
        new Vector2Int(0, 1), new Vector2Int(0, -1),
        new Vector2Int(1, 1), new Vector2Int(1, -1),
        new Vector2Int(-1, 1), new Vector2Int(-1, -1)
    };

    readonly int width, height;
    readonly Func<int, int, bool> isWalkable;

    public int LastNodesExpanded { get; private set; }

    public GridPathfinder(int width, int height, Func<int, int, bool> isWalkable)
    {
        this.width = width;
        this.height = height;
        this.isWalkable = isWalkable;
    }

    public List<Vector2Int> FindPath(Vector2Int start, Vector2Int goal,
                                     Func<Vector2Int, int> extraCost = null)
    {
        LastNodesExpanded = 0;
        if (!isWalkable(start.x, start.y) || !isWalkable(goal.x, goal.y)) return null;
        if (start == goal) return new List<Vector2Int>();

        var gCost = new int[width, height];
        var parent = new Vector2Int[width, height];
        var closed = new bool[width, height];
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                gCost[x, y] = int.MaxValue;

        var open = new MinHeap();
        gCost[start.x, start.y] = 0;
        open.Push(start, Heuristic(start, goal));

        while (open.Count > 0)
        {
            var current = open.Pop();
            if (closed[current.x, current.y]) continue;   
            closed[current.x, current.y] = true;
            LastNodesExpanded++;

            if (current == goal) return Reconstruct(parent, start, goal);

            foreach (var dir in Directions)
            {
                int nx = current.x + dir.x, ny = current.y + dir.y;
                if (!isWalkable(nx, ny) || closed[nx, ny]) continue;

                bool diagonal = dir.x != 0 && dir.y != 0;
                if (diagonal &&
                    (!isWalkable(current.x + dir.x, current.y) ||
                     !isWalkable(current.x, current.y + dir.y)))
                    continue;   

                var neighbour = new Vector2Int(nx, ny);
                int stepCost = diagonal ? DiagonalCost : StraightCost;
                if (extraCost != null) stepCost += Mathf.Max(0, extraCost(neighbour));

                int tentativeG = gCost[current.x, current.y] + stepCost;
                if (tentativeG >= gCost[nx, ny]) continue;

                gCost[nx, ny] = tentativeG;
                parent[nx, ny] = current;
                open.Push(neighbour, tentativeG + Heuristic(neighbour, goal));
            }
        }
        return null;   
    }

    static int Heuristic(Vector2Int a, Vector2Int b)
    {
        int dx = Mathf.Abs(a.x - b.x);
        int dy = Mathf.Abs(a.y - b.y);
        return StraightCost * (dx + dy) + (DiagonalCost - 2 * StraightCost) * Mathf.Min(dx, dy);
    }

    static List<Vector2Int> Reconstruct(Vector2Int[,] parent, Vector2Int start, Vector2Int goal)
    {
        var path = new List<Vector2Int>();
        var c = goal;
        while (c != start)
        {
            path.Add(c);
            c = parent[c.x, c.y];
        }
        path.Reverse();
        return path;
    }

    class MinHeap
    {
        readonly List<(Vector2Int node, int priority)> items = new List<(Vector2Int, int)>();
        public int Count => items.Count;

        public void Push(Vector2Int node, int priority)
        {
            items.Add((node, priority));
            int i = items.Count - 1;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (items[p].priority <= items[i].priority) break;
                (items[p], items[i]) = (items[i], items[p]);
                i = p;
            }
        }

        public Vector2Int Pop()
        {
            var top = items[0].node;
            int last = items.Count - 1;
            items[0] = items[last];
            items.RemoveAt(last);

            int i = 0;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, smallest = i;
                if (l < items.Count && items[l].priority < items[smallest].priority) smallest = l;
                if (r < items.Count && items[r].priority < items[smallest].priority) smallest = r;
                if (smallest == i) break;
                (items[smallest], items[i]) = (items[i], items[smallest]);
                i = smallest;
            }
            return top;
        }
    }
}