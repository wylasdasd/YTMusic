using System.Text.RegularExpressions;

namespace CommonHelp;

/// <summary>
/// 功能职责：把可能进入日志的文本做密钥遮蔽，并在非详细场景按 UTF-16 安全边界截断超长正文。不写文件、不依赖任何日志框架。
/// 方法群组：遮蔽（<see cref="MaskSecrets"/>）、截断（<see cref="TruncateForLog"/>）、组合（<see cref="SanitizeForLog"/>）。
/// </summary>
public static partial class LogTextSanitizer
{
    /// <summary>非 Debug 级别默认截断字符数。</summary>
    public const int DefaultMaxChars = 4000;

    // 截断前预扫描余量：避免密钥起始位置靠近 maxChars 时在边界被截断而漏脱敏。
    private const int PreMaskMarginChars = 512;

    /// <summary>
    /// 功能作用：遮蔽 Authorization / Bearer / 常见键值与 JSON 密钥字段的值。
    /// </summary>
    /// <param name="text">任意日志候选文本，可空。</param>
    /// <returns>遮蔽后的字符串；空输入原样返回空串。</returns>
    public static string MaskSecrets(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var masked = JsonSecretRegex().Replace(text, "${prefix}***${suffix}");
        masked = AuthorizationValueRegex().Replace(masked, "${prefix}***");
        masked = BearerTokenRegex().Replace(masked, "${prefix}***");
        masked = KeyValueSecretRegex().Replace(masked, "${prefix}***");
        return masked;
    }

    /// <summary>
    /// 功能作用：非详细模式时把超长文本按 UTF-16 安全边界截成 <paramref name="maxChars"/> 并追加原文长度说明。
    /// </summary>
    /// <param name="text">输入文本，可空。</param>
    /// <param name="verbose">为 true（对应 Debug）时不截断。</param>
    /// <param name="maxChars">最大保留字符数。</param>
    /// <returns>截断或原文；空输入为空串。</returns>
    public static string TruncateForLog(string? text, bool verbose, int maxChars = DefaultMaxChars)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        if (verbose || maxChars <= 0 || text.Length <= maxChars)
            return text;

        var safeLen = TextLinesHelp.AdjustUtf16Length(text, maxChars);
        return string.Format(Texts.TruncatedFormat, text[..safeLen], text.Length);
    }

    /// <summary>
    /// 功能作用：先遮蔽密钥，再按级别截断，供请求体 / 工具正文写日志前调用。非详细模式对超大文本仅扫描前缀窗口以避免全量正则开销。
    /// </summary>
    /// <param name="text">原文，可空。</param>
    /// <param name="verbose">为 true 时保留全文（仍脱敏）。</param>
    /// <param name="maxChars">最大保留字符数。</param>
    /// <returns>可安全写入日志的文本。</returns>
    public static string SanitizeForLog(string? text, bool verbose, int maxChars = DefaultMaxChars)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        if (verbose || maxChars <= 0)
            return MaskSecrets(text);

        var originalLength = text.Length;
        var windowLimit = maxChars <= int.MaxValue - PreMaskMarginChars
            ? maxChars + PreMaskMarginChars
            : int.MaxValue;
        var sliced = originalLength > windowLimit;
        var candidate = sliced
            ? text[..TextLinesHelp.AdjustUtf16Length(text, windowLimit)]
            : text;

        var masked = MaskSecrets(candidate);
        if (masked.Length > maxChars)
        {
            var safeLen = TextLinesHelp.AdjustUtf16Length(masked, maxChars);
            return string.Format(Texts.TruncatedFormat, masked[..safeLen], originalLength);
        }

        return sliced
            ? string.Format(Texts.TruncatedFormat, masked, originalLength)
            : masked;
    }

    [GeneratedRegex(@"(?<prefix>(?i)""(?:apiKey|api_key|api-key|x-api-key|authorization|access_token|refresh_token|client_secret|private_key|password|passwd|token|secret|cookie|set-cookie)""\s*:\s*"")[^""]+(?<suffix>"")", RegexOptions.CultureInvariant)]
    private static partial Regex JsonSecretRegex();

    [GeneratedRegex(@"(?<prefix>(?i)\bAuthorization\s*[=:]\s*)(?:(?:Bearer|Basic|Digest|Token)\s+)?[^\s\r\n,;""'&]+", RegexOptions.CultureInvariant)]
    private static partial Regex AuthorizationValueRegex();

    [GeneratedRegex(@"(?<prefix>(?i)\bBearer\s+)[A-Za-z0-9._\-+=/]+", RegexOptions.CultureInvariant)]
    private static partial Regex BearerTokenRegex();

    [GeneratedRegex(@"(?<prefix>(?i)\b(?:api[_-]?key|x-api-key|access[_-]?token|refresh[_-]?token|client[_-]?secret|password|passwd|token|secret)\s*[=:]\s*[""']?)[^\s""'&,;]+", RegexOptions.CultureInvariant)]
    private static partial Regex KeyValueSecretRegex();

    /// <summary>本辅助的截断说明模板。</summary>
    public static class Texts
    {
        /// <summary>用于：<see cref="TruncateForLog"/> 超长截断后缀；{0}=保留前缀，{1}=原文长度。</summary>
        public const string TruncatedFormat = "{0}…(truncated, {1} chars)";
    }
}
