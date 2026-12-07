using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

public class Planet : MonoBehaviour
{
    [Header("Références")]
    public Transform viewer;

    [Header("Paramètres de Taille")]
    public float radius = 100f;

    [Header("Paramètres du Relief")]
    public float noiseStrength = 50f;
    public float baseRoughness = 1.5f;
    [Range(1, 8)]
    public int octaves = 5;

    [Header("Paramètres LOD (Quadtree)")]
    [Range(0, 10)]
    public int maxLodLevel = 7;
    public float lodDistanceMultiplier = 8.0f;

    [Header("Apparence")]
    public Gradient colorGradient;
    public Material planetMaterial;

    [Header("Résolution par Chunk")]
    [Range(2, 128)]
    public int resolution = 32;

    public NoiseFilter noiseFilter;
    public NativeArray<int> PermutationTable { get; private set; }

    private TerrainChunk[] rootChunks;
    private JobHandle _activeJobsHandle;

    void Start()
    {
        EnsurePermutationTable();

        if (viewer == null)
        {
            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null) viewer = playerObj.transform;
            else if (Camera.main != null) viewer = Camera.main.transform;
        }

        if (viewer == null)
        {
            Debug.LogError("Aucun viewer trouvé ! Glissez votre joueur dans le champ Viewer.");
            return;
        }

        noiseFilter = new NoiseFilter();
        noiseFilter.strength = noiseStrength;
        noiseFilter.baseRoughness = baseRoughness;
        noiseFilter.numLayers = octaves;

        GeneratePlanet();
        SpawnPlayerOnRandomSurface();
    }

    void Update()
    {
        if (viewer == null) return;

        if (rootChunks != null)
        {
            foreach (TerrainChunk chunk in rootChunks)
            {
                if (chunk != null)
                {
                    chunk.UpdateChunk(viewer.position);
                }
            }
        }
    }

    public void EnsurePermutationTable()
    {
        if (!PermutationTable.IsCreated)
        {
            PermutationTable = new NativeArray<int>(512, Allocator.Persistent);
            SimplexNoise.FillPermutationTable(PermutationTable);
        }
    }

    public void RegisterJob(JobHandle handle)
    {
        _activeJobsHandle = JobHandle.CombineDependencies(_activeJobsHandle, handle);
    }

    public void SpawnPlayerOnRandomSurface()
    {
        // On s'assure que les 6 faces racines ont leur collider prêt avant le spawn initial
        if (rootChunks != null)
        {
            foreach (TerrainChunk chunk in rootChunks)
            {
                if (chunk != null) chunk.CompleteImmediately();
            }
        }

        Vector3 randomDir = Random.onUnitSphere;
        float elevation = noiseFilter != null ? noiseFilter.Evaluate(randomDir) : 0f;
        Vector3 spawnPosition = transform.position + randomDir * (radius + elevation + 10f);

        Rigidbody rb = viewer.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
            viewer.position = spawnPosition;
            rb.position = spawnPosition;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = false;
        }
        else
        {
            viewer.position = spawnPosition;
        }

        Debug.Log("Joueur positionné à la surface en : " + viewer.position);
    }

    public void GeneratePlanet()
    {
        EnsurePermutationTable();
        DisposeAllChunks();

        foreach (Transform child in transform)
        {
            if (child != null)
            {
                if (Application.isPlaying) Destroy(child.gameObject);
                else DestroyImmediate(child.gameObject);
            }
        }

        if (noiseFilter == null)
        {
            noiseFilter = new NoiseFilter();
        }
        noiseFilter.strength = noiseStrength;
        noiseFilter.baseRoughness = baseRoughness;
        noiseFilter.numLayers = octaves;

        rootChunks = new TerrainChunk[6];
        Vector3[] directions = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };

        for (int i = 0; i < 6; i++)
        {
            rootChunks[i] = new TerrainChunk(0, Vector2.zero, 1f, directions[i], this, transform);
        }
    }

    private void DisposeAllChunks()
    {
        if (rootChunks == null) return;

        for (int i = 0; i < rootChunks.Length; i++)
        {
            if (rootChunks[i] != null)
            {
                rootChunks[i].DisposeChunk();
                rootChunks[i] = null;
            }
        }
    }

    private void OnDestroy()
    {
        DisposeAllChunks();

        if (!_activeJobsHandle.IsCompleted)
        {
            _activeJobsHandle.Complete();
        }

        if (PermutationTable.IsCreated)
        {
            PermutationTable.Dispose();
        }
    }
}