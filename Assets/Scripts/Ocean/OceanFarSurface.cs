using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Extends the detailed patch with a mesh that shares every vertex on its inner border.</summary>
internal sealed class OceanFarSurface
{
    private const int RadialSegments = 16;
    private const float OuterHalfSize = 850f;

    private readonly Mesh mesh;
    private readonly MeshRenderer renderer;
    private Vector2 builtSize;
    private Vector2Int builtSegments;

    public Transform Transform => renderer != null ? renderer.transform : null;
    public bool Visible => renderer != null && renderer.enabled;

    public OceanFarSurface(Transform water, Material material)
    {
        var surface = new GameObject("Far Ocean", typeof(MeshFilter), typeof(MeshRenderer));
        surface.hideFlags = HideFlags.DontSave;
        surface.layer = water.gameObject.layer;
        surface.transform.SetParent(water, false);
        mesh = new Mesh { name = "Far Ocean", hideFlags = HideFlags.DontSave };
        surface.GetComponent<MeshFilter>().sharedMesh = mesh;
        renderer = surface.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    public void SetVisible(bool visible)
    {
        if (renderer != null) renderer.enabled = visible;
    }

    public void Update(Vector2 size, float cellSize, Bounds nearBounds, MaterialPropertyBlock properties)
    {
        var segments = new Vector2Int(Mathf.Clamp(Mathf.CeilToInt(size.x / cellSize), 1, 256),
            Mathf.Clamp(Mathf.CeilToInt(size.y / cellSize), 1, 256));
        if (size != builtSize || segments != builtSegments) Rebuild(size, segments);
        float wavePadding = nearBounds.size.x - size.x;
        mesh.bounds = new Bounds(Vector3.zero,
            new Vector3(OuterHalfSize * 2f + wavePadding, nearBounds.size.y, OuterHalfSize * 2f + wavePadding));
        renderer.SetPropertyBlock(properties);
    }

    private void Rebuild(Vector2 size, Vector2Int segments)
    {
        int perimeter = 2 * (segments.x + segments.y);
        var vertices = new Vector3[perimeter * (RadialSegments + 1)];
        var uv = new Vector2[vertices.Length];
        var triangles = new int[perimeter * RadialSegments * 6];
        int edge = 0;
        for (int side = 0; side < 4; side++)
        {
            int count = side % 2 == 0 ? segments.y : segments.x;
            for (int i = 0; i < count; i++, edge++)
            {
                float t = (float)i / count - 0.5f;
                Vector2 border = side switch
                {
                    0 => new Vector2(-0.5f, t),
                    1 => new Vector2(t, 0.5f),
                    2 => new Vector2(0.5f, -t),
                    _ => new Vector2(-t, -0.5f)
                };
                Vector2 inner = Vector2.Scale(border, size);
                Vector2 outer = border * (2f * OuterHalfSize);
                for (int ring = 0; ring <= RadialSegments; ring++)
                {
                    float fraction = (float)ring / RadialSegments;
                    Vector2 point = Vector2.Lerp(inner, outer, fraction * fraction);
                    int index = ring * perimeter + edge;
                    vertices[index] = new Vector3(point.x, 0f, point.y);
                    uv[index] = point;
                    if (ring == RadialSegments) continue;
                    int next = ring * perimeter + (edge + 1) % perimeter;
                    int triangle = index * 6;
                    triangles[triangle] = index;
                    triangles[triangle + 1] = index + perimeter;
                    triangles[triangle + 2] = next;
                    triangles[triangle + 3] = next;
                    triangles[triangle + 4] = index + perimeter;
                    triangles[triangle + 5] = next + perimeter;
                }
            }
        }
        mesh.Clear();
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        builtSize = size;
        builtSegments = segments;
    }

    public void Dispose()
    {
        if (renderer != null) Object.Destroy(renderer.gameObject);
        Object.Destroy(mesh);
    }
}
