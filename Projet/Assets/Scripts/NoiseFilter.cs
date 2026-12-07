using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
/// <summary>
/// Évaluation mathématique pure compatible Jobs & Burst (sans API Unity non thread-safe).
/// </summary>
public struct NoiseFilterBurst
{
    public static float Evaluate(
        float3 point,
        in NoiseSettings settings,
        [ReadOnly] NativeArray<int> permTable)
    {
        const float continentFrequency = 0.15f;
        float maskValue = SimplexNoise.EvaluateBurst(
            point.x * continentFrequency,
            point.y * continentFrequency,
            point.z * continentFrequency,
            permTable);

        float continentMask = math.unlerp(-0.1f, 0.5f, maskValue);
        continentMask = math.clamp(continentMask, 0f, 1f);
        continentMask = math.pow(continentMask, 3f);
        continentMask = math.smoothstep(0f, 1f, continentMask);

        float noiseValue = 0f;
        float frequency = settings.baseRoughness * 2f;
        float amplitude = 1f;
        float weight = 1f;

        int layers = math.max(0, settings.numLayers);
        for (int i = 0; i < layers; i++)
        {
            float x = point.x * frequency + settings.center.x;
            float y = point.y * frequency + settings.center.y;
            float z = point.z * frequency + settings.center.z;

            float v = SimplexNoise.EvaluateBurst(x, y, z, permTable);

            v = 1f - math.abs(v);
            v *= v;
            v *= weight;
            weight = math.clamp(v * 2f, 0f, 1f);

            noiseValue += v * amplitude;
            frequency *= settings.roughness;
            amplitude *= settings.persistence;
        }

        noiseValue = math.max(0f, noiseValue - settings.minValue);

        return noiseValue * settings.strength * continentMask;
    }
}

public class NoiseFilter
{
    public float strength = 50f;
    public float baseRoughness = 1.5f;
    public float roughness = 2f;
    public float persistence = 0.5f;
    public Vector3 center;
    public float minValue = 0f;
    public int numLayers = 5;

    /// <summary>
    /// Crée un instantané blittable des paramètres actuels pour la planification d'un Job.
    /// </summary>
    public NoiseSettings ToSettings()
    {
        return new NoiseSettings
        {
            strength = strength,
            baseRoughness = baseRoughness,
            roughness = roughness,
            persistence = persistence,
            center = center,
            minValue = minValue,
            numLayers = numLayers
        };
    }

    public float Evaluate(Vector3 point)
    {
        float continentFrequency = 0.15f;
        float maskValue = SimplexNoise.Evaluate(
            point.x * continentFrequency,
            point.y * continentFrequency,
            point.z * continentFrequency);

        float continentMask = Mathf.InverseLerp(-0.1f, 0.5f, maskValue);
        continentMask = Mathf.Pow(continentMask, 3f);
        continentMask = Mathf.SmoothStep(0f, 1f, continentMask);

        float noiseValue = 0;
        float frequency = baseRoughness * 2f;
        float amplitude = 1;
        float weight = 1f;

        for (int i = 0; i < numLayers; i++)
        {
            float x = point.x * frequency + center.x;
            float y = point.y * frequency + center.y;
            float z = point.z * frequency + center.z;

            float v = SimplexNoise.Evaluate(x, y, z);

            v = 1 - Mathf.Abs(v);
            v *= v;
            v *= weight;
            weight = Mathf.Clamp01(v * 2f);

            noiseValue += v * amplitude;
            frequency *= roughness;
            amplitude *= persistence;
        }

        noiseValue = Mathf.Max(0, noiseValue - minValue);

        return noiseValue * strength * continentMask;
    }
}