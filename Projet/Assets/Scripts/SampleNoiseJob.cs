using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

[BurstCompile]
public struct SampleNoiseJob : IJobParallelFor
{
    [ReadOnly] public NativeArray<int> permutationTable;
    public NativeArray<float> results;
    public float3 origin;
    public float frequency;

    public void Execute(int index)
    {
        float3 samplePos = (origin + new float3(index, index * 0.5f, index * 0.25f)) * frequency;
        results[index] = SimplexNoise.EvaluateBurst(samplePos.x, samplePos.y, samplePos.z, permutationTable);
    }
}