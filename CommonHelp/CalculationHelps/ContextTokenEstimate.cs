namespace AIRouter.Tools.Ai;

/// <summary>
/// 功能职责：本地估算文本 token，不调用模型、不按厂商精确分词。
/// 方法群组：按字符串估算。
/// </summary>
public static class ContextTokenEstimate
{
    /// <summary>一张图按低清图块粗算，仅供占用展示。</summary>
    public const int TokensPerImage = 170;

    /// <summary>每条 message 的角色 / 分隔开销。</summary>
    public const int TokensPerMessage = 4;

    /// <summary>
    /// 功能作用：按中英混排粗算 token。汉字约 1 token，其它字符约 4 个算 1 token。
    /// </summary>
    /// <param name="text">任意文本；空则 0。</param>
    /// <returns>估算的正整数 token；空为 0。</returns>
    public static int EstimateText(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return 0;

        var cjk = 0;
        var other = 0;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
                continue;
            if (IsCjk(c))
                cjk++;
            else
                other++;
        }

        var tokens = cjk + (other + 3) / 4;
        return tokens > 0 ? tokens : 0;
    }

    /// <summary>
    /// 功能作用：若干图片的估算 token。
    /// </summary>
    /// <param name="imageCount">图片张数。</param>
    /// <returns>张数 × <see cref="TokensPerImage"/>。</returns>
    public static int EstimateImages(int imageCount) =>
        imageCount <= 0 ? 0 : imageCount * TokensPerImage;

    private static bool IsCjk(char c) =>
        c >= 0x2E80 && c <= 0x9FFF
        || c >= 0xF900 && c <= 0xFAFF
        || c >= 0xFF00 && c <= 0xFFEF;
}
