using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Tracks water contacts and maintains a short-lived foam field in ocean coordinates.</summary>
internal sealed class OceanFoamField : IDisposable
{
    private const int TileSize = 8;
    private const float StepInterval = 1f / 24f;
    private const float DiscoveryInterval = 0.2f;
    private const float DesiredCellSize = 0.24f;
    private const int MaxDimension = 672;

    [StructLayout(LayoutKind.Sequential)]
    private struct Stamp
    {
        public Vector4 shape;
        public Vector4 motion;
    }

    private sealed class Actor
    {
        public OceanFoamSource source;
        public Bounds localBounds;
        public bool hasBounds, hasColliderBounds, hasPose, touching;
        public Vector3 position;
        public Vector2 heading;
        public float waterHeight;
    }

    private readonly OceanSurface ocean;
    private readonly ComputeShader shader;
    private readonly int kernel;
    private readonly RenderTexture[] textures = new RenderTexture[2];
    private readonly Dictionary<Transform, Actor> actors = new Dictionary<Transform, Actor>();
    private readonly List<Transform> removed = new List<Transform>();
    private readonly List<GameObject> roots = new List<GameObject>();
    private readonly List<Collider> colliders = new List<Collider>();
    private readonly List<Renderer> renderers = new List<Renderer>();
    private readonly List<OceanFoamSource> sources = new List<OceanFoamSource>();
    private readonly List<Stamp> stamps = new List<Stamp>();
    private readonly List<Vector2Int> links = new List<Vector2Int>();
    private int[] heads;
    private ComputeBuffer stampBuffer, headBuffer, linkBuffer;
    private int front, width, height, columns, rows;
    private float cellSize, lastStep, nextDiscovery;
    private Vector2Int origin;
    private bool hasHistory, discover = true;

    public OceanFoamField(OceanSurface ocean, ComputeShader shader)
    {
        this.ocean = ocean;
        this.shader = shader;
        kernel = shader.FindKernel("UpdateFoam");
        OceanVisualEvents.Changed += OnVisualsChanged;
    }

    private void OnVisualsChanged(Scene scene)
    {
        if (scene == ocean.gameObject.scene) discover = true;
    }

    public void Update(float time, Vector2 patchOffset, float maxWaveHeight, int waveCount, Vector4 group,
        Vector4[] waveX, Vector4[] waveZ, float crestGain, MaterialPropertyBlock properties)
    {
        EnsureField();
        if (!hasHistory || time - lastStep >= StepInterval)
        {
            float dt = hasHistory ? time - lastStep : StepInterval;
            if (discover || time >= nextDiscovery)
            {
                DiscoverActors();
                nextDiscovery = time + DiscoveryInterval;
                discover = false;
            }

            Vector2 centerCell = patchOffset / cellSize;
            Vector2Int nextOrigin = new Vector2Int(
                Mathf.RoundToInt(centerCell.x) - width / 2, Mathf.RoundToInt(centerCell.y) - height / 2);
            Vector2 lower = (Vector2)nextOrigin * cellSize;
            Vector2 upper = lower + new Vector2(width, height) * cellSize;
            Array.Fill(heads, -1);
            stamps.Clear();
            links.Clear();
            foreach (var entry in actors)
                UpdateActor(entry.Key, entry.Value, dt, time, patchOffset, maxWaveHeight, lower, upper);

            EnsureBuffer(ref stampBuffer, stamps.Count, Marshal.SizeOf<Stamp>());
            EnsureBuffer(ref linkBuffer, links.Count, 2 * sizeof(int));
            if (stamps.Count > 0) stampBuffer.SetData(stamps);
            if (links.Count > 0) linkBuffer.SetData(links);
            headBuffer.SetData(heads);

            int back = 1 - front;
            Vector2Int shift = nextOrigin - origin;
            shader.SetTexture(kernel, "_PreviousFoam", textures[front]);
            shader.SetTexture(kernel, "_NextFoam", textures[back]);
            shader.SetBuffer(kernel, "_FoamStamps", stampBuffer);
            shader.SetBuffer(kernel, "_FoamTileHeads", headBuffer);
            shader.SetBuffer(kernel, "_FoamTileLinks", linkBuffer);
            shader.SetInts("_FoamSize", width, height);
            shader.SetInts("_FoamHistoryOffset", shift.x, shift.y);
            shader.SetInt("_FoamTileColumns", columns);
            shader.SetInt("_FoamHistoryReady", hasHistory ? 1 : 0);
            shader.SetVector("_FoamBounds", new Vector4(lower.x, lower.y, cellSize, time));
            shader.SetVector("_FoamDecay", new Vector4(Mathf.Pow(0.5f, dt / 0.48f), Mathf.Pow(0.5f, dt / 0.85f)));
            shader.SetFloat("_CrestFoamGain", crestGain);
            shader.SetFloat("_OceanWaveCount", waveCount);
            shader.SetVector("_OceanGroup", group);
            shader.SetVectorArray("_OceanWaveX", waveX);
            shader.SetVectorArray("_OceanWaveZ", waveZ);
            shader.Dispatch(kernel, columns, rows, 1);
            textures[back].GenerateMips();

            front = back;
            origin = nextOrigin;
            lastStep = time;
            hasHistory = true;
        }

        properties.SetTexture("_OceanFoamTexture", textures[front]);
        properties.SetVector("_OceanFoamUV", new Vector4(origin.x * cellSize, origin.y * cellSize,
            1f / (width * cellSize), 1f / (height * cellSize)));
        properties.SetFloat("_OceanFoamReady", 1f);
    }

    private void EnsureField()
    {
        Vector2 size = ocean.Size;
        float targetCell = Mathf.Max(DesiredCellSize, (Mathf.Max(size.x, size.y) + 2f) / (MaxDimension - 2));
        int targetWidth = Mathf.CeilToInt((size.x + 2f) / targetCell) + 2;
        int targetHeight = Mathf.CeilToInt((size.y + 2f) / targetCell) + 2;
        if (width == targetWidth && height == targetHeight && cellSize == targetCell &&
            textures[0].IsCreated() && textures[1].IsCreated()) return;

        ReleaseTextures();
        width = targetWidth;
        height = targetHeight;
        cellSize = targetCell;
        columns = (width + TileSize - 1) / TileSize;
        rows = (height + TileSize - 1) / TileSize;
        heads = new int[columns * rows];
        headBuffer?.Release();
        headBuffer = new ComputeBuffer(heads.Length, sizeof(int));
        for (int i = 0; i < textures.Length; i++)
        {
            var texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = "Ocean Foam History",
                hideFlags = HideFlags.HideAndDontSave,
                enableRandomWrite = true,
                useMipMap = true,
                autoGenerateMips = false,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 2,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.Create();
            textures[i] = texture;
        }
        hasHistory = false;
    }

    private void DiscoverActors()
    {
        foreach (Actor actor in actors.Values)
        {
            actor.hasBounds = false;
            actor.hasColliderBounds = false;
            actor.source = null;
        }

        ocean.gameObject.scene.GetRootGameObjects(roots);
        foreach (GameObject root in roots)
        {
            root.GetComponentsInChildren(false, sources);
            foreach (OceanFoamSource source in sources)
            {
                if (!source.isActiveAndEnabled) continue;
                Actor actor = GetActor(source.transform);
                actor.source = source;
                if (source.OverrideBounds)
                    AddBounds(actor, source.WaterlineBounds);
            }

            root.GetComponentsInChildren(false, colliders);
            foreach (Collider collider in colliders)
            {
                if (!collider.enabled || collider.isTrigger) continue;
                OceanFoamSource source = FindSource(collider.transform);
                Rigidbody body = collider.attachedRigidbody;
                Transform owner = source != null ? source.transform : body != null ? body.transform : collider.transform;
                if (source != null && source.OverrideBounds) continue;
                Actor actor = GetActor(owner);
                AddBounds(actor, GetColliderBounds(collider, owner));
                actor.hasColliderBounds = true;
            }

            root.GetComponentsInChildren(false, renderers);
            foreach (Renderer renderer in renderers)
            {
                if (!renderer.enabled || renderer.transform == ocean.transform || ocean.IsFarSurface(renderer.transform) ||
                    !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer || renderer is SpriteRenderer)) continue;

                // Prefer physical bounds when a renderer belongs to an existing collider group.
                bool hasColliderBounds = false;
                for (Transform parent = renderer.transform; parent != null; parent = parent.parent)
                {
                    if (!actors.TryGetValue(parent, out Actor candidate)) continue;
                    if (candidate.hasColliderBounds || (candidate.source != null && candidate.source.OverrideBounds))
                    {
                        hasColliderBounds = true;
                        break;
                    }
                }
                if (hasColliderBounds) continue;
                OceanFoamSource source = FindSource(renderer.transform);
                Rigidbody body = renderer.GetComponentInParent<Rigidbody>();
                Transform owner = source != null ? source.transform : body != null ? body.transform : renderer.transform;
                Actor actor = GetActor(owner);
                if (source != null && source.OverrideBounds) continue;
                AddBounds(actor, TransformBounds(renderer.localBounds, owner.worldToLocalMatrix * renderer.localToWorldMatrix));
            }
        }

        removed.Clear();
        foreach (var entry in actors)
        {
            if (!entry.Value.hasBounds && entry.Value.source != null)
                AddBounds(entry.Value, entry.Value.source.WaterlineBounds);
            if (entry.Key == null || !entry.Key.gameObject.activeInHierarchy || !entry.Value.hasBounds)
                removed.Add(entry.Key);
        }
        foreach (Transform owner in removed) actors.Remove(owner);
    }

    private Actor GetActor(Transform owner)
    {
        if (!actors.TryGetValue(owner, out Actor actor))
            actors.Add(owner, actor = new Actor());
        return actor;
    }

    private static OceanFoamSource FindSource(Transform child)
    {
        OceanFoamSource source = child.GetComponentInParent<OceanFoamSource>();
        return source != null && source.isActiveAndEnabled ? source : null;
    }

    private static void AddBounds(Actor actor, Bounds bounds)
    {
        if (actor.hasBounds) actor.localBounds.Encapsulate(bounds);
        else actor.localBounds = bounds;
        actor.hasBounds = true;
    }

    private static Bounds GetColliderBounds(Collider collider, Transform owner)
    {
        Bounds local;
        switch (collider)
        {
            case BoxCollider box:
                local = new Bounds(box.center, box.size);
                break;
            case SphereCollider sphere:
                local = new Bounds(sphere.center, Vector3.one * (2f * sphere.radius));
                break;
            case CapsuleCollider capsule:
                Vector3 size = Vector3.one * (2f * capsule.radius);
                size[capsule.direction] = Mathf.Max(size[capsule.direction], capsule.height);
                local = new Bounds(capsule.center, size);
                break;
            case MeshCollider mesh when mesh.sharedMesh != null:
                local = mesh.sharedMesh.bounds;
                break;
            default:
                return TransformBounds(collider.bounds, owner.worldToLocalMatrix);
        }
        return TransformBounds(local, owner.worldToLocalMatrix * collider.transform.localToWorldMatrix);
    }

    private static Bounds TransformBounds(Bounds bounds, Matrix4x4 matrix)
    {
        Vector3 e = bounds.extents;
        Vector3 size = new Vector3(
            Mathf.Abs(matrix.m00) * e.x + Mathf.Abs(matrix.m01) * e.y + Mathf.Abs(matrix.m02) * e.z,
            Mathf.Abs(matrix.m10) * e.x + Mathf.Abs(matrix.m11) * e.y + Mathf.Abs(matrix.m12) * e.z,
            Mathf.Abs(matrix.m20) * e.x + Mathf.Abs(matrix.m21) * e.y + Mathf.Abs(matrix.m22) * e.z);
        return new Bounds(matrix.MultiplyPoint3x4(bounds.center), size * 2f);
    }

    private void UpdateActor(Transform owner, Actor actor, float dt, float time, Vector2 patchOffset,
        float maxWaveHeight, Vector2 lower, Vector2 upper)
    {
        if (owner == null || !owner.gameObject.activeInHierarchy || owner.gameObject.scene != ocean.gameObject.scene)
            return;

        Transform water = ocean.transform;
        Matrix4x4 relative = water.worldToLocalMatrix * owner.localToWorldMatrix;
        Bounds bounds = TransformBounds(actor.localBounds, relative);
        Vector3 point = bounds.center;
        point.x += patchOffset.x;
        point.z += patchOffset.y;
        Vector3 forward = relative.MultiplyVector(Vector3.forward);
        Vector2 heading = new Vector2(forward.x, forward.z).normalized;
        if (heading.sqrMagnitude < 0.5f) heading = Vector2.up;
        Vector2 right = new Vector2(heading.y, -heading.x);
        Vector3 worldX = relative.MultiplyVector(Vector3.right) * actor.localBounds.extents.x;
        Vector3 worldY = relative.MultiplyVector(Vector3.up) * actor.localBounds.extents.y;
        Vector3 worldZ = relative.MultiplyVector(Vector3.forward) * actor.localBounds.extents.z;
        Vector2 x = new Vector2(worldX.x, worldX.z), y = new Vector2(worldY.x, worldY.z), z = new Vector2(worldZ.x, worldZ.z);
        Vector2 halfSize = new Vector2(
            Mathf.Abs(Vector2.Dot(x, right)) + Mathf.Abs(Vector2.Dot(y, right)) + Mathf.Abs(Vector2.Dot(z, right)),
            Mathf.Abs(Vector2.Dot(x, heading)) + Mathf.Abs(Vector2.Dot(y, heading)) + Mathf.Abs(Vector2.Dot(z, heading)));
        halfSize = Vector2.Max(halfSize, Vector2.one * 0.20f);

        bool hadPose = actor.hasPose;
        Vector3 previous = hadPose ? actor.position : point;
        bool wasTouching = actor.touching;
        float previousHeight = actor.waterHeight;
        Vector2 previousHeading = actor.heading;
        actor.position = point;
        actor.heading = heading;
        actor.hasPose = true;
        actor.touching = false;

        Vector2 center = new Vector2(point.x, point.z);
        float radius = halfSize.magnitude + 1f;
        if (center.x + radius < lower.x || center.y + radius < lower.y ||
            center.x - radius > upper.x || center.y - radius > upper.y) return;

        Vector3 delta = point - previous;
        Vector2 travel = new Vector2(delta.x, delta.z);
        bool continuous = hadPose && delta.sqrMagnitude < Mathf.Max(6f, radius * radius * 4f);
        float speed = continuous ? travel.magnitude / dt : 0f;
        float turnSpeed = continuous ? Mathf.Abs(Vector2.SignedAngle(previousHeading, heading)) * Mathf.Deg2Rad * halfSize.magnitude / dt : 0f;
        float verticalSpeed = continuous ? Mathf.Abs(delta.y) / dt : 0f;
        float top = bounds.extents.y;
        bool crossed = continuous &&
            Mathf.Min(previous.y, point.y) - top <= maxWaveHeight &&
            Mathf.Max(previous.y, point.y) + top >= -maxWaveHeight;
        if (!crossed && (point.y - top > maxWaveHeight + 0.1f || point.y + top < -maxWaveHeight - 0.1f))
            return;

        Vector3 waterSample = water.TransformPoint(new Vector3(point.x - patchOffset.x, 0f, point.z - patchOffset.y));
        waterSample.y = ocean.GetHeight(waterSample, time);
        float surface = water.InverseTransformPoint(waterSample).y;
        float depth = surface - point.y;
        actor.waterHeight = surface;
        float tolerance = wasTouching ? 0.12f : 0.045f;
        bool touching = Mathf.Abs(depth) <= top + tolerance;
        actor.touching = touching;
        OceanFoamSource source = actor.source;
        float strength = source != null ? source.Strength : 1f;
        bool automatic = source == null || source.EmitOnMotion;
        if (strength <= 0f) return;
        float burst = touching && source != null ? source.TakeBurst() : 0f;

        // Check a fast crossing between samples, so short-lived impacts do not require a surface pose.
        if (automatic && crossed && !touching && !wasTouching &&
            (previous.y - surface) * (point.y - surface) < 0f)
        {
            float crossing = Mathf.InverseLerp(previous.y, point.y, surface);
            Vector2 impact = Vector2.Lerp(new Vector2(previous.x, previous.z), center, crossing);
            AddStamp(impact, heading, halfSize + Vector2.one * 0.18f, Mathf.Clamp01(verticalSpeed * 0.20f) * strength,
                0.33f, lower);
            return;
        }
        if (!touching) return;

        float waterMotion = continuous && wasTouching ? Mathf.Abs(surface - previousHeight - delta.y) / dt : 0f;
        float agitation = Mathf.Max(speed * 0.78f + turnSpeed * 0.30f, verticalSpeed * 0.52f + waterMotion * 0.24f);
        float contactAmount = automatic ? Mathf.SmoothStep(0f, 1f, agitation / 0.82f) : 0f;
        if (automatic && continuous && !wasTouching)
            contactAmount = Mathf.Max(contactAmount, Mathf.Clamp01(verticalSpeed * 0.45f));
        contactAmount = Mathf.Max(contactAmount, burst) * strength;

        if (contactAmount > 0.02f)
        {
            float ringWidth = Mathf.Clamp(0.30f + halfSize.x * 0.16f, 0.34f, 0.62f);
            AddStamp(center, heading, halfSize, contactAmount, ringWidth, lower);
        }

        if (!automatic || !wasTouching || speed < 0.10f) return;
        Vector2 motion = travel.normalized;
        float span = Mathf.Abs(Vector2.Dot(heading, motion)) * halfSize.y +
            Mathf.Abs(Vector2.Dot(right, motion)) * halfSize.x;
        Vector2 wakeCenter = center - motion * (span * 0.88f + travel.magnitude * 0.45f);
        Vector2 wakeSize = new Vector2(Mathf.Clamp(halfSize.x * 0.70f, 0.34f, 1.8f),
            Mathf.Clamp(travel.magnitude * 0.70f + speed * 0.17f, 0.44f, 2.7f));
        AddStamp(wakeCenter, motion, wakeSize, Mathf.Clamp01(speed * 0.79f) * strength, 0f, lower);
    }

    private void AddStamp(Vector2 center, Vector2 heading, Vector2 halfSize, float amount, float ringWidth, Vector2 lower)
    {
        Vector2 right = new Vector2(heading.y, -heading.x);
        Vector2 radius = new Vector2(Mathf.Abs(right.x) * halfSize.x + Mathf.Abs(heading.x) * halfSize.y,
            Mathf.Abs(right.y) * halfSize.x + Mathf.Abs(heading.y) * halfSize.y) + Vector2.one * (ringWidth * 1.6f);
        float tileSize = TileSize * cellSize;
        int xMin = Mathf.Max(0, Mathf.FloorToInt((center.x - radius.x - lower.x) / tileSize));
        int yMin = Mathf.Max(0, Mathf.FloorToInt((center.y - radius.y - lower.y) / tileSize));
        int xMax = Mathf.Min(columns - 1, Mathf.FloorToInt((center.x + radius.x - lower.x) / tileSize));
        int yMax = Mathf.Min(rows - 1, Mathf.FloorToInt((center.y + radius.y - lower.y) / tileSize));
        if (xMin > xMax || yMin > yMax) return;
        int index = stamps.Count;
        stamps.Add(new Stamp
        {
            shape = new Vector4(center.x, center.y, halfSize.x, halfSize.y),
            motion = new Vector4(heading.x, heading.y, Mathf.Clamp01(amount), ringWidth)
        });
        for (int ty = yMin; ty <= yMax; ty++)
        for (int tx = xMin; tx <= xMax; tx++)
        {
            int tile = ty * columns + tx;
            links.Add(new Vector2Int(index, heads[tile]));
            heads[tile] = links.Count - 1;
        }
    }

    private static void EnsureBuffer(ref ComputeBuffer buffer, int count, int stride)
    {
        if (buffer != null && buffer.count >= count) return;
        buffer?.Release();
        buffer = new ComputeBuffer(Mathf.NextPowerOfTwo(Mathf.Max(1, count)), stride);
    }

    private void ReleaseTextures()
    {
        foreach (RenderTexture texture in textures)
        {
            if (texture == null) continue;
            texture.Release();
            UnityEngine.Object.Destroy(texture);
        }
    }

    public void Dispose()
    {
        OceanVisualEvents.Changed -= OnVisualsChanged;
        ReleaseTextures();
        stampBuffer?.Release();
        headBuffer?.Release();
        linkBuffer?.Release();
    }
}
