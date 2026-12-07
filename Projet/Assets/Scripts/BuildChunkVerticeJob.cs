using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

[BurstCompile]
public struct BuildChunkVerticesJob : IJobParallelFor
{
    [ReadOnly] public NativeArray<int> permutationTable;
    public NoiseSettings noiseSettings;

    public int resolution;
    public float radius;
    public float extent;
    public float2 offset;

    public float3 localUp;
    public float3 axisA;
    public float3 axisB;

    [WriteOnly] public NativeArray<float3> vertices;
    [WriteOnly] public NativeArray<float> elevations;

    public void Execute(int index)
    {
        int x = index % resolution;
        int y = index / resolution;

        float denom = math.max(1, resolution - 1);
        float2 uv = new float2(x, y) / denom;
        float2 chunkPercent = offset + uv * extent;

        float3 pointOnUnitCube = localUp
            + (chunkPercent.x - 0.5f) * 2f * axisA
            + (chunkPercent.y - 0.5f) * 2f * axisB;

        float3 sq = pointOnUnitCube * pointOnUnitCube;

        float3 pointOnUnitSphere = new float3(
            pointOnUnitCube.x * math.sqrt(math.max(0f, 1f - sq.y * 0.5f - sq.z * 0.5f + (sq.y * sq.z) / 3f)),
            pointOnUnitCube.y * math.sqrt(math.max(0f, 1f - sq.x * 0.5f - sq.z * 0.5f + (sq.x * sq.z) / 3f)),
            pointOnUnitCube.z * math.sqrt(math.max(0f, 1f - sq.x * 0.5f - sq.y * 0.5f + (sq.x * sq.y) / 3f))
        );

        float elevation = NoiseFilterBurst.Evaluate(
            pointOnUnitSphere,
            in noiseSettings,
            permutationTable);

        elevations[index] = elevation;
        vertices[index] = pointOnUnitSphere * (radius + elevation);
    }
}