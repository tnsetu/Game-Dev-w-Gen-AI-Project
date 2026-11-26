using UnityEngine;

[RequireComponent(typeof(EnemyAI))]
public class EnemyDebugLines : MonoBehaviour
{
    public KeyCode toggleKey = KeyCode.F1;
    public bool visible = true;

    [Header("Look")]
    public float lineWidth = 0.08f;
    [Tooltip("Drawn this far towards the camera, so the ground and 3D models can't hide the lines.")]
    public float z = -6f;
    public int sortingOrder = 50;
    [Tooltip("Optional. Leave empty to use Unity's built-in Sprites/Default material.")]
    public Material lineMaterial;

    const int CircleSegments = 48;

    EnemyAI enemy;
    LineRenderer pathLine, visionCircle, fleeCircle, dangerCircle;

    void Awake()
    {
        enemy = GetComponent<EnemyAI>();
        if (lineMaterial == null) lineMaterial = new Material(Shader.Find("Sprites/Default"));

        pathLine = MakeLine("Debug Path", false);
        visionCircle = MakeLine("Debug Vision", true);
        fleeCircle = MakeLine("Debug Flee Range", true);
        dangerCircle = MakeLine("Debug Danger Zone", true);
    }

    LineRenderer MakeLine(string name, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;   
        lr.loop = loop;
        lr.widthMultiplier = lineWidth;
        lr.material = lineMaterial;
        lr.sortingOrder = sortingOrder;
        lr.numCapVertices = 2;
        lr.positionCount = 0;
        return lr;
    }

    void Update()
    {
        if (Input.GetKeyDown(toggleKey)) visible = !visible;
    }

    void LateUpdate()
    {
        bool show = visible && enemy.map != null && enemy.map.Grid != null &&
                    enemy.CurrentState != EnemyState.Hide;

        Vector3 me = Flat(transform.position);
        Color stateColour = EnemyAI.StateColour(enemy.CurrentState);

        if (show && enemy.IsDirectChasing && enemy.player != null)
        {
            SetColour(pathLine, Color.white);
            pathLine.positionCount = 2;
            pathLine.SetPosition(0, me);
            pathLine.SetPosition(1, Flat(enemy.player.transform.position));
        }
        else if (show)
        {
            var path = enemy.CurrentPath;
            int start = enemy.PathIndex;
            int count = Mathf.Max(0, path.Count - start);
            SetColour(pathLine, Color.white);
            pathLine.positionCount = count > 0 ? count + 1 : 0;
            if (count > 0)
            {
                pathLine.SetPosition(0, me);
                for (int i = 0; i < count; i++)
                    pathLine.SetPosition(i + 1, Flat(enemy.map.CellToWorld(path[start + i])));
            }
        }
        else pathLine.positionCount = 0;

        DrawCircle(visionCircle, show, me, enemy.visionRange, stateColour);

        bool hasSword = enemy.player != null && enemy.player.HasSword;
        DrawCircle(fleeCircle, show && hasSword, me, enemy.fleeTriggerRange, Color.cyan);

        bool fleeing = enemy.CurrentState == EnemyState.Flee && enemy.player != null;
        DrawCircle(dangerCircle, show && fleeing,
                   fleeing ? Flat(enemy.player.transform.position) : me,
                   enemy.dangerRadius, new Color(1f, 0.25f, 0.25f, 0.6f));
    }

    void DrawCircle(LineRenderer lr, bool show, Vector3 centre, float radius, Color colour)
    {
        if (!show) { lr.positionCount = 0; return; }
        SetColour(lr, colour);
        lr.positionCount = CircleSegments;
        for (int i = 0; i < CircleSegments; i++)
        {
            float a = i * Mathf.PI * 2f / CircleSegments;
            lr.SetPosition(i, centre + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius);
        }
    }

    static void SetColour(LineRenderer lr, Color c)
    {
        lr.startColor = c;
        lr.endColor = c;
    }

    Vector3 Flat(Vector3 p) => new Vector3(p.x, p.y, z);
}