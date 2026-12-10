using System.Security.Cryptography;
using System.Text;
using System.Text.Unicode;

namespace CommonHelp.FileHelps;

/// <summary>
/// 功能职责：文本文件的编码/BOM/换行检测、唯一匹配与按原样写回。供工作区 edit_file 与检查点还原共用。
/// 方法群组：检测、匹配、写回。
/// </summary>
public static class TextFileEditHelp
{
    static TextFileEditHelp()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>检测到的文本文件特征。</summary>
    public sealed record TextFileProfile(
        Encoding Encoding,
        bool HasUtf8Bom,
        string LineEnding,
        string NewLineSequence);

    /// <summary>匹配失败原因。</summary>
    public enum TextMatchFailure
    {
        NotFound,
        NotUnique,
        LineEndingOnlyMismatch
    }

    /// <summary>
    /// 功能作用：读取字节并检测 UTF-8/UTF-16 BOM 与 predominant 换行风格。
    /// 输入：文件绝对路径。
    /// 输出：编码配置与换行序列（"\r\n" / "\n" / "\r"）。
    /// </summary>
    public static TextFileProfile ReadProfile(string absolutePath)
    {
        var bytes = File.ReadAllBytes(absolutePath);
        return DetectProfile(bytes);
    }

    /// <summary>
    /// 功能作用：从字节检测编码与换行（无路径 IO）。
    /// </summary>
    public static TextFileProfile DetectProfile(ReadOnlySpan<byte> bytes)
    {
        var offset = 0;
        var hasUtf8Bom = false;
        Encoding encoding;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            hasUtf8Bom = true;
            encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            offset = 3;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            encoding = Encoding.Unicode;
            offset = 2;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            encoding = Encoding.BigEndianUnicode;
            offset = 2;
        }
        else
        {
            encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }

        var body = bytes[offset..];
        var lineEnding = DetectLineEnding(body, encoding);
        var newLine = lineEnding switch
        {
            "CRLF" => "\r\n",
            "CR" => "\r",
            _ => "\n"
        };
        return new TextFileProfile(encoding, hasUtf8Bom, lineEnding, newLine);
    }

    /// <summary>
    /// 功能作用：判断字节是否为可安全按文本编辑的编码（合法 UTF-8，或带 UTF-16LE/BE BOM）。
    /// 无 BOM 的非 UTF-8 字节（如 GBK/二进制）返回 false，防止覆盖产生乱码。
    /// </summary>
    public static bool IsSupportedEditableEncoding(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
            return true;

        return IsUtf8(bytes);
    }

    /// <summary>
    /// 功能作用：判断字节是否为合法 UTF-8（含可选 UTF-8 BOM）。不写盘、不改文件。
    /// 输入：文件原始字节。
    /// 输出：合法 UTF-8 为 true（空文件为 true）；UTF-16 BOM、GBK 等非法序列为 false。
    /// </summary>
    public static bool IsUtf8(ReadOnlySpan<byte> bytes) => Utf8.IsValid(bytes);

    /// <summary>
    /// 功能作用：按 UTF-8 解码供 read_files（有 UTF-8 BOM 则跳过；非法字节替换为 U+FFFD）。逻辑换行统一为 \n。不写盘。
    /// 输入：文件原始字节。
    /// 输出：供模型阅读的逻辑文本。
    /// </summary>
    public static string DecodeUtf8ForRead(ReadOnlySpan<byte> bytes)
    {
        var body = SkipUtf8Bom(bytes);
        return NormalizeNewlinesForMatch(Encoding.UTF8.GetString(body));
    }

    /// <summary>
    /// 功能作用：按原始字节统计换行（看 0x0D/0x0A，不依赖文本编码）。
    /// 输入：文件原始字节。
    /// 输出：<c>CRLF</c> / <c>CR</c> / <c>LF</c>。
    /// </summary>
    public static string DetectLineEndingFromBytes(ReadOnlySpan<byte> bytes)
    {
        var body = SkipUtf8Bom(bytes);
        var crlf = 0;
        var lf = 0;
        var cr = 0;
        for (var i = 0; i < body.Length; i++)
        {
            if (body[i] == (byte)'\r')
            {
                if (i + 1 < body.Length && body[i + 1] == (byte)'\n')
                {
                    crlf++;
                    i++;
                }
                else
                    cr++;
            }
            else if (body[i] == (byte)'\n')
                lf++;
        }

        if (crlf >= lf && crlf >= cr && crlf > 0)
            return "CRLF";
        if (cr > lf && cr > 0)
            return "CR";
        return "LF";
    }

    /// <summary>
    /// 功能作用：解码为用于匹配的字符串（逻辑换行统一为 \n，不丢其它字符）。
    /// </summary>
    public static string DecodeForMatch(ReadOnlySpan<byte> bytes, TextFileProfile profile)
    {
        var offset = profile.HasUtf8Bom ? 3 : 0;
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            offset = 2;
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            offset = 2;

        var text = profile.Encoding.GetString(bytes[offset..]);
        return NormalizeNewlinesForMatch(text);
    }

    /// <summary>
    /// 功能作用：在文件逻辑文本上查找唯一 oldText（先字面量，再换行归一化）。
    /// 输出：匹配区间 [start, length) 基于逻辑文本；失败时给出原因与附近上下文。
    /// </summary>
    public static bool TryFindUniqueMatch(
        string fileLogicalText,
        string oldText,
        out int start,
        out int length,
        out TextMatchFailure? failure,
        out string? diagnostic)
    {
        start = 0;
        length = 0;
        failure = null;
        diagnostic = null;

        if (string.IsNullOrEmpty(oldText))
        {
            failure = TextMatchFailure.NotFound;
            diagnostic = "old_text 为空。";
            return false;
        }

        var first = fileLogicalText.IndexOf(oldText, StringComparison.Ordinal);
        if (first >= 0)
        {
            var last = fileLogicalText.LastIndexOf(oldText, StringComparison.Ordinal);
            if (first != last)
            {
                failure = TextMatchFailure.NotUnique;
                diagnostic = BuildNearContext(fileLogicalText, first);
                return false;
            }

            start = first;
            length = oldText.Length;
            return true;
        }

        var normalizedFile = NormalizeNewlinesForMatch(fileLogicalText);
        var normalizedOld = NormalizeNewlinesForMatch(oldText);
        var normFirst = normalizedFile.IndexOf(normalizedOld, StringComparison.Ordinal);
        if (normFirst < 0)
        {
            failure = TextMatchFailure.NotFound;
            diagnostic = BuildNearLineContext(normalizedFile, normalizedOld);
            return false;
        }

        var normLast = normalizedFile.LastIndexOf(normalizedOld, StringComparison.Ordinal);
        if (normFirst != normLast)
        {
            failure = TextMatchFailure.NotUnique;
            diagnostic = BuildNearContext(normalizedFile, normFirst);
            return false;
        }

        failure = TextMatchFailure.LineEndingOnlyMismatch;
        diagnostic = "字面量未命中，但归一化换行后唯一匹配；将按文件换行风格写回。";
        start = normFirst;
        length = normalizedOld.Length;
        return true;
    }

    /// <summary>
    /// 功能作用：将 newText 的换行调整为文件风格后原子写回（同目录临时文件写完后替换），保留 BOM/编码。
    /// </summary>
    public static void WriteTextPreservingProfile(string absolutePath, TextFileProfile profile, string content)
    {
        var adjusted = AdaptNewlines(content, profile.NewLineSequence);
        var encoding = ResolveWriteEncoding(profile);
        var directory = Path.GetDirectoryName(absolutePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var tempPath = Path.Combine(
            string.IsNullOrEmpty(directory) ? Path.GetTempPath() : directory,
            $".{Path.GetFileName(absolutePath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempPath, adjusted, encoding);
            File.Move(tempPath, absolutePath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch
            {
                // 临时文件清理失败不掩盖原始写入异常。
            }
            throw;
        }
    }

    /// <summary>
    /// 功能作用：按目标编码与换行计算写盘后的精确字节数（含 BOM 前导字节）。
    /// </summary>
    public static int GetEncodedByteCount(string content, TextFileProfile profile)
    {
        var adjusted = AdaptNewlines(content, profile.NewLineSequence);
        var encoding = ResolveWriteEncoding(profile);
        return encoding.GetPreamble().Length + encoding.GetByteCount(adjusted);
    }

    private static Encoding ResolveWriteEncoding(TextFileProfile profile) =>
        profile.HasUtf8Bom
            ? new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)
            : profile.Encoding is UTF8Encoding
                ? new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                : profile.Encoding;

    /// <summary>
    /// 功能作用：解析 edit_file 新建时指定的文本编码，生成写盘用 <see cref="TextFileProfile"/>（换行固定 LF）。
    /// 用于：AIRouter.Tools <c>WorkspaceFileService.CreateFile</c>、<c>DefaultToolSafetyInterceptor.CheckWriteToFile</c>。
    /// 输入：<paramref name="encodingName"/> 为空或省略时为 utf-8 无 BOM。
    /// 输出：成功时 <paramref name="profile"/> 可用；失败时 <paramref name="error"/> 说明原因。
    /// </summary>
    public static bool TryResolveCreateTextProfile(
        string? encodingName,
        out TextFileProfile profile,
        out string? error)
    {
        profile = default!;
        error = null;
        var name = encodingName?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            profile = Utf8NoBomLfProfile();
            return true;
        }

        var key = name.Replace('_', '-').ToLowerInvariant();
        switch (key)
        {
            case "utf-8":
            case "utf8":
                profile = Utf8NoBomLfProfile();
                return true;
            case "utf-8-bom":
            case "utf8-bom":
                profile = new TextFileProfile(new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), true, "LF", "\n");
                return true;
            case "utf-16le":
            case "utf-16":
            case "unicode":
                profile = new TextFileProfile(Encoding.Unicode, false, "LF", "\n");
                return true;
            case "utf-16be":
            case "utf-16-be":
                profile = new TextFileProfile(Encoding.BigEndianUnicode, false, "LF", "\n");
                return true;
            default:
                var option = EncodingHelp.TextHexEncodings.FirstOrDefault(o =>
                    string.Equals(o.Id, key, StringComparison.OrdinalIgnoreCase));
                if (option is null)
                {
                    error =
                        $"不支持的 encoding：{encodingName}。支持 utf-8（默认）、utf-8-bom、utf-16le、utf-16be、ascii、latin1、gb2312、gbk、gb18030、big5。";
                    return false;
                }

                try
                {
                    var enc = Encoding.GetEncoding(option.CodePageName);
                    profile = new TextFileProfile(enc, false, "LF", "\n");
                    return true;
                }
                catch (Exception ex)
                {
                    error = $"无法加载 encoding {encodingName}：{ex.Message}";
                    return false;
                }
        }
    }

    private static TextFileProfile Utf8NoBomLfProfile() =>
        new(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), false, "LF", "\n");

    /// <summary>
    /// 功能作用：计算逻辑文本 SHA256（十六进制小写），供 read_files content_hash 与测试校验。
    /// </summary>
    public static string ComputeContentHash(string logicalText) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(NormalizeNewlinesForMatch(logicalText)))).ToLowerInvariant();

    /// <summary>
    /// 功能作用：统计 oldText 在逻辑文本中的全部出现位置，生成「出现次数 + 行号」诊断文本
    /// （oldText 换行先归一化再匹配；行号按 \n 计、从 1 开始；只统计不重叠命中）。
    /// 输入：换行已归一化的逻辑文本；要统计的旧文本；最多列出的出现次数（超出部分以「等」收尾）。
    /// 输出：形如「old_text 出现 3 处：L12、L87、L204」；未出现返回 null。同步纯计算，无 IO。
    /// </summary>
    public static string? DescribeOccurrences(string logicalText, string oldText, int maxListedOccurrences = 5)
    {
        var normalizedOld = NormalizeNewlinesForMatch(oldText);
        if (normalizedOld.Length == 0)
            return null;

        var maxListed = Math.Max(1, maxListedOccurrences);
        var listedOffsets = new List<int>(maxListed);
        var total = 0;
        var search = 0;
        while (search <= logicalText.Length)
        {
            var hit = logicalText.IndexOf(normalizedOld, search, StringComparison.Ordinal);
            if (hit < 0)
                break;
            total++;
            if (listedOffsets.Count < maxListed)
                listedOffsets.Add(hit);
            search = hit + normalizedOld.Length;
        }

        if (total == 0)
            return null;

        var lineNumbers = string.Join("、", listedOffsets.Select(offset => "L" + (1 + CountNewlinesBefore(logicalText, offset))));
        return $"old_text 出现 {total} 处：{lineNumbers}{(total > listedOffsets.Count ? " 等" : "")}";
    }

    private static int CountNewlinesBefore(string text, int index)
    {
        var count = 0;
        for (var i = 0; i < index; i++)
        {
            if (text[i] == '\n')
                count++;
        }

        return count;
    }

    private static ReadOnlySpan<byte> SkipUtf8Bom(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
            ? bytes[3..]
            : bytes;

    private static string DetectLineEnding(ReadOnlySpan<byte> body, Encoding encoding)
    {
        try
        {
            var text = encoding.GetString(body);
            var crlf = 0;
            var lf = 0;
            var cr = 0;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        crlf++;
                        i++;
                    }
                    else
                        cr++;
                }
                else if (text[i] == '\n')
                    lf++;
            }

            if (crlf >= lf && crlf >= cr && crlf > 0)
                return "CRLF";
            if (cr > lf && cr > 0)
                return "CR";
            return "LF";
        }
        catch
        {
            return "LF";
        }
    }

    private static string NormalizeNewlinesForMatch(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static string AdaptNewlines(string text, string newLineSequence)
    {
        var normalized = NormalizeNewlinesForMatch(text);
        if (newLineSequence == "\n")
            return normalized;
        return normalized.Replace("\n", newLineSequence, StringComparison.Ordinal);
    }

    private static string BuildNearLineContext(string normalizedFile, string normalizedOld)
    {
        if (string.IsNullOrEmpty(normalizedFile))
            return "文件为空。";

        var fileLines = normalizedFile.Split('\n');
        var searchLines = normalizedOld.Split('\n');
        var queryTokens = searchLines
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var bestStart = 0;
        var bestScore = 0;
        if (queryTokens.Length > 0)
        {
            var window = Math.Clamp(searchLines.Length, 1, 12);
            for (var start = 0; start < fileLines.Length; start++)
            {
                var end = Math.Min(fileLines.Length, start + window);
                var score = 0;
                foreach (var token in queryTokens)
                {
                    var lineScore = 0;
                    for (var row = start; row < end; row++)
                    {
                        var candidate = fileLines[row].Trim();
                        if (candidate.Length == 0)
                            continue;
                        if (string.Equals(candidate, token, StringComparison.Ordinal))
                        {
                            lineScore = 4;
                            break;
                        }
                        if (candidate.Contains(token, StringComparison.Ordinal)
                            || token.Contains(candidate, StringComparison.Ordinal))
                        {
                            lineScore = Math.Max(lineScore, 2);
                        }
                    }

                    score += lineScore;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestStart = start;
                }
            }
        }

        var ctxStart = Math.Max(0, bestStart - 2);
        var ctxEnd = Math.Min(fileLines.Length, bestStart + Math.Clamp(searchLines.Length, 3, 6) + 2);
        var sb = new StringBuilder();
        sb.Append("最接近片段（L").Append(ctxStart + 1).Append("-L").Append(ctxEnd).AppendLine("）：");
        for (var i = ctxStart; i < ctxEnd; i++)
        {
            var lineText = fileLines[i];
            if (lineText.Length > 160)
                lineText = lineText[..160] + "…";
            sb.Append('L').Append(i + 1).Append('|').AppendLine(lineText);
            if (sb.Length >= 600)
                break;
        }

        return sb.ToString().TrimEnd();
    }

    private static string BuildNearContext(string text, int index)
    {
        if (string.IsNullOrEmpty(text))
            return "文件为空。";
        var start = Math.Max(0, index - 40);
        var len = Math.Min(120, text.Length - start);
        var slice = text.Substring(start, len).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
        return $"附近上下文（偏移 {start}）：{slice}";
    }
}
