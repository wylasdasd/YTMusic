using System.Numerics;

namespace AIRouter.Tools.Coding;

/// <summary>
/// 功能职责：向量相似度纯计算（硬件 SIMD 加速、Top-K 堆排序）。无 IO、无 HTTP。
/// 方法群组：余弦相似度、Top-K 选取。
/// </summary>
public static class VectorSimilarity
{
    /// <summary>
    /// 功能作用：计算两向量的余弦相似度；维数不一致或零向量时返回 0。支持 SIMD 硬件指令集加速。
    /// </summary>
    public static float CosineSimilarity(IReadOnlyList<float> a, IReadOnlyList<float> b)
    {
        if (a.Count == 0 || a.Count != b.Count)
            return 0f;

        if (a is float[] arrA && b is float[] arrB)
            return CosineSimilaritySpan(arrA.AsSpan(), arrB.AsSpan());

        double dot = 0;
        double normA = 0;
        double normB = 0;
        for (var i = 0; i < a.Count; i++)
        {
            var va = a[i];
            var vb = b[i];
            dot += va * vb;
            normA += va * va;
            normB += vb * vb;
        }

        if (normA <= 0 || normB <= 0)
            return 0f;

        return (float)(dot / (Math.Sqrt(normA) * Math.Sqrt(normB)));
    }

    /// <summary>
    /// 功能作用：基于 ReadOnlySpan 计算余弦相似度，使用 SIMD 并行指令加速点积与模长平方。
    /// </summary>
    public static float CosineSimilaritySpan(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length == 0 || a.Length != b.Length)
            return 0f;

        double dot = 0;
        double normA = 0;
        double normB = 0;

        var i = 0;
        if (Vector.IsHardwareAccelerated && a.Length >= Vector<float>.Count)
        {
            var vDot = Vector<float>.Zero;
            var vNormA = Vector<float>.Zero;
            var vNormB = Vector<float>.Zero;
            var step = Vector<float>.Count;
            var limit = a.Length - step;

            while (i <= limit)
            {
                var va = new Vector<float>(a.Slice(i));
                var vb = new Vector<float>(b.Slice(i));
                vDot += va * vb;
                vNormA += va * va;
                vNormB += vb * vb;
                i += step;
            }

            for (var j = 0; j < step; j++)
            {
                dot += vDot[j];
                normA += vNormA[j];
                normB += vNormB[j];
            }
        }

        for (; i < a.Length; i++)
        {
            var va = a[i];
            var vb = b[i];
            dot += va * vb;
            normA += va * va;
            normB += vb * vb;
        }

        if (normA <= 0 || normB <= 0)
            return 0f;

        return (float)(dot / (Math.Sqrt(normA) * Math.Sqrt(normB)));
    }

    /// <summary>
    /// 功能作用：按与 query 的余弦相似度降序取前 K 个索引（K 不超过候选数）。
    /// 采用 PriorityQueue 小顶堆维护，避免全量排序与大数组分配。
    /// </summary>
    public static IReadOnlyList<int> TopKIndices(IReadOnlyList<float[]> vectors, IReadOnlyList<float> query, int k)
    {
        if (vectors.Count == 0 || k <= 0)
            return [];

        var targetK = Math.Min(k, vectors.Count);
        var pq = new PriorityQueue<int, float>(targetK);

        for (var i = 0; i < vectors.Count; i++)
        {
            var score = CosineSimilarity(vectors[i], query);
            if (pq.Count < targetK)
            {
                pq.Enqueue(i, score);
            }
            else if (pq.TryPeek(out _, out var minScore) && score > minScore)
            {
                pq.Dequeue();
                pq.Enqueue(i, score);
            }
        }

        var result = new int[pq.Count];
        for (var i = result.Length - 1; i >= 0; i--)
        {
            pq.TryDequeue(out var index, out _);
            result[i] = index;
        }

        return result;
    }
}
