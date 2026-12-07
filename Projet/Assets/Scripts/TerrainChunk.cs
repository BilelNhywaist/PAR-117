using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

public class TerrainChunk
{
    public GameObject meshObj;
    private Mesh mesh;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private MeshCollider meshCollider;

    // Paramètres Quadtree
    private TerrainChunk[] children;
    private bool hasChildren;
    private int lodLevel;
    private Vector2 offset;
    private float extent;

    // Paramètres Planète
    private Vector3 localUp, axisA, axisB;
    private Planet planet;
    private Vector3 centerPointOnPlanet;

    // État du Job parallèle du chunk
    private JobHandle _vertexJobHandle;
    private NativeArray<float3> _jobVertices;
    private NativeArray<float> _jobElevations;
    private int _jobResolution;
    private bool _hasPendingJob;

    // Cache des triangles par résolution
    private static readonly Dictionary<int, int[]> TrianglesCache = new Dictionary<int, int[]>();

    public TerrainChunk(int lodLevel, Vector2 offset, float extent, Vector3 localUp, Planet planet, Transform parent)
    {
        this.lodLevel = lodLevel;
        this.offset = offset;
        this.extent = extent;
        this.localUp = localUp;
        this.planet = planet;

        axisA = new Vector3(localUp.y, localUp.z, localUp.x);
        axisB = Vector3.Cross(localUp, axisA);

        meshObj = new GameObject($"Chunk_LOD{lodLevel}");
        meshObj.transform.parent = parent;
        meshObj.transform.localPosition = Vector3.zero;
        meshObj.transform.localRotation = Quaternion.identity;

        meshRenderer = meshObj.AddComponent<MeshRenderer>();
        meshFilter = meshObj.AddComponent<MeshFilter>();
        meshCollider = meshObj.AddComponent<MeshCollider>();

        if (planet.planetMaterial != null)
        {
            meshRenderer.sharedMaterial = planet.planetMaterial;
        }

        mesh = new Mesh();
        meshFilter.sharedMesh = mesh;

        Vector2 centerPercent = offset + new Vector2(0.5f, 0.5f) * extent;
        Vector3 pointOnCube = localUp + (centerPercent.x - 0.5f) * 2f * axisA + (centerPercent.y - 0.5f) * 2f * axisB;
        centerPointOnPlanet = pointOnCube.normalized * planet.radius;

        StartConstructMeshJob();
    }

    public void UpdateChunk(Vector3 viewerPosition)
    {
        if (_hasPendingJob && _vertexJobHandle.IsCompleted)
        {
            ApplyCompletedMesh();
        }

        float distanceToViewer = Vector3.Distance(centerPointOnPlanet, viewerPosition);
        float lodThreshold = planet.radius * extent * planet.lodDistanceMultiplier;

        if (distanceToViewer < lodThreshold && lodLevel < planet.maxLodLevel)
        {
            if (!hasChildren)
            {
                Subdivide();
            }

            if (children != null)
            {
                foreach (TerrainChunk child in children)
                {
                    if (child != null) child.UpdateChunk(viewerPosition);
                }
            }
        }
        else
        {
            if (hasChildren)
            {
                Merge();
            }
        }
    }

    public void CompleteImmediately()
    {
        if (_hasPendingJob)
        {
            ApplyCompletedMesh();
        }
    }

    private void Subdivide()
    {
        children = new TerrainChunk[4];
        float halfExtent = extent * 0.5f;

        children[0] = new TerrainChunk(lodLevel + 1, offset + new Vector2(0, halfExtent), halfExtent, localUp, planet, meshObj.transform);
        children[1] = new TerrainChunk(lodLevel + 1, offset + new Vector2(halfExtent, halfExtent), halfExtent, localUp, planet, meshObj.transform);
        children[2] = new TerrainChunk(lodLevel + 1, offset, halfExtent, localUp, planet, meshObj.transform);
        children[3] = new TerrainChunk(lodLevel + 1, offset + new Vector2(halfExtent, 0), halfExtent, localUp, planet, meshObj.transform);

        hasChildren = true;
    }

    public void Merge()
    {
        if (hasChildren && children != null)
        {
            for (int i = 0; i < 4; i++)
            {
                if (children[i] != null)
                {
                    children[i].Merge();
                    children[i].DisposeChunk();
                    if (children[i].meshObj != null)
                    {
                        if (Application.isPlaying) Object.Destroy(children[i].meshObj);
                        else Object.DestroyImmediate(children[i].meshObj);
                    }
                    children[i] = null;
                }
            }
            children = null;
            hasChildren = false;
        }
    }

    public void DisposeChunk()
    {
        if (hasChildren && children != null)
        {
            for (int i = 0; i < 4; i++)
            {
                if (children[i] != null)
                {
                    children[i].DisposeChunk();
                }
            }
        }

        if (_hasPendingJob)
        {
            _vertexJobHandle.Complete();
            _hasPendingJob = false;
        }

        if (_jobVertices.IsCreated) _jobVertices.Dispose();
        if (_jobElevations.IsCreated) _jobElevations.Dispose();
    }

    private void StartConstructMeshJob()
    {
        DisposeChunk();
        planet.EnsurePermutationTable();

        int res = planet.resolution;
        int vertexCount = res * res;

        _jobResolution = res;
        _jobVertices = new NativeArray<float3>(vertexCount, Allocator.TempJob);
        _jobElevations = new NativeArray<float>(vertexCount, Allocator.TempJob);

        NoiseSettings settings = planet.noiseFilter != null
            ? planet.noiseFilter.ToSettings()
            : new NoiseSettings
            {
                strength = planet.noiseStrength,
                baseRoughness = planet.baseRoughness,
                roughness = 2f,
                persistence = 0.5f,
                center = float3.zero,
                minValue = 0f,
                numLayers = planet.octaves
            };

        var job = new BuildChunkVerticesJob
        {
            permutationTable = planet.PermutationTable,
            noiseSettings = settings,
            resolution = res,
            radius = planet.radius,
            extent = extent,
            offset = new float2(offset.x, offset.y),
            localUp = new float3(localUp.x, localUp.y, localUp.z),
            axisA = new float3(axisA.x, axisA.y, axisA.z),
            axisB = new float3(axisB.x, axisB.y, axisB.z),
            vertices = _jobVertices,
            elevations = _jobElevations
        };

        _vertexJobHandle = job.Schedule(vertexCount, 64);
        _hasPendingJob = true;

        planet.RegisterJob(_vertexJobHandle);
    }

    private void ApplyCompletedMesh()
    {
        if (!_hasPendingJob) return;

        _vertexJobHandle.Complete();
        _hasPendingJob = false;

        int res = _jobResolution;
        int vertexCount = res * res;

        Vector3[] managedVertices = new Vector3[vertexCount];
        Color[] managedColors = new Color[vertexCount];

        for (int i = 0; i < vertexCount; i++)
        {
            float3 v = _jobVertices[i];
            managedVertices[i] = new Vector3(v.x, v.y, v.z);

            if (planet.colorGradient != null)
            {
                float colorPercent = Mathf.InverseLerp(0f, planet.noiseStrength, _jobElevations[i]);
                managedColors[i] = planet.colorGradient.Evaluate(colorPercent);
            }
            else
            {
                managedColors[i] = new Color(0.3f, 0.6f, 0.3f);
            }
        }

        if (_jobVertices.IsCreated) _jobVertices.Dispose();
        if (_jobElevations.IsCreated) _jobElevations.Dispose();

        int[] triangles = GetOrCreateTriangles(res);

        mesh.Clear();
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.vertices = managedVertices;
        mesh.triangles = triangles;
        mesh.colors = managedColors;
        mesh.RecalculateNormals();

        if (meshCollider != null)
        {
            meshCollider.sharedMesh = null;
            meshCollider.sharedMesh = mesh;
        }
    }

    private static int[] GetOrCreateTriangles(int res)
    {
        int triangleCount = (res - 1) * (res - 1) * 6;
        if (TrianglesCache.TryGetValue(res, out int[] cached) && cached.Length == triangleCount)
        {
            return cached;
        }

        int[] triangles = new int[triangleCount];
        int triIndex = 0;

        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                if (x != res - 1 && y != res - 1)
                {
                    int i = x + y * res;
                    triangles[triIndex] = i;
                    triangles[triIndex + 1] = i + res + 1;
                    triangles[triIndex + 2] = i + res;
                    triangles[triIndex + 3] = i;
                    triangles[triIndex + 4] = i + 1;
                    triangles[triIndex + 5] = i + res + 1;
                    triIndex += 6;
                }
            }
        }

        TrianglesCache[res] = triangles;
        return triangles;
    }
}