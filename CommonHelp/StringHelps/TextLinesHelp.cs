using System.Text.RegularExpressions;

namespace CommonHelp;

/// <summary>
/// 功能职责：多行文本统计（行数、非空、去重、单词、字符）。
/// </summary>
public sealed record TextLineStats(
    int LineCount,
    int NonEmptyLineCount,
    int UniqueLineCount,
    int WordCount,
    int CharCount,
    int CharNoWhitespaceCount);

/// <summary>
/// 功能职责：多行文本操作结果（处理后的文本与状态提示）。
/// </summary>
public sealed record TextLinesOperationResult(string Output, string StatusMessage);

/// <summary>
/// 功能职责：多行文本去重、排序、去空行、裁剪空白与行级统计。不负责文件读写。
/// 方法群组：统计、去重、排序、去空行、裁剪、超长折行、UTF-16 截断。
/// </summary>
public static partial class TextLinesHelp
{
    [GeneratedRegex(@"\p{L}[\p{L}\p{M}]*|\p{N}+")]
    private static partial Regex WordTokenRegex();
    /// <summary>
    /// 功能作用：统计行数、非空行数、去重行数、单词数与字符数。
    /// </summary>
    /// <param name="text">多行文本。</param>
    /// <param name="applyTrim">统计去重前是否 trim 每行。</param>
    /// <param name="removeEmpty">去重统计是否忽略空行。</param>
    /// <param name="ignoreCase">去重是否忽略大小写。</param>
    /// <returns>统计快照。</returns>
    public static TextLineStats ComputeStats(string? text, bool applyTrim, bool removeEmpty, bool ignoreCase)
    {
        var rawLines = SplitLines(text ?? string.Empty);
        var lineCount = rawLines.Count;
        var nonEmptyLineCount = rawLines.Count(line => !string.IsNullOrWhiteSpace(line));
        var comparer = ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        var normalizedLines = rawLines.Select(line => applyTrim ? line.Trim() : line);
        if (removeEmpty)
            normalizedLines = normalizedLines.Where(line => !string.IsNullOrWhiteSpace(line));

        var uniqueLineCount = new HashSet<string>(normalizedLines, comparer).Count;
        var charCount = text?.Length ?? 0;
        var charNoWhitespaceCount = string.IsNullOrEmpty(text) ? 0 : text.Count(c => !char.IsWhiteSpace(c));
        var wordCount = CountWords(text ?? string.Empty);
        return new TextLineStats(lineCount, nonEmptyLineCount, uniqueLineCount, wordCount, charCount, charNoWhitespaceCount);
    }

    /// <summary>
    /// 功能作用：多行文本去重。keepOrder 为 true 时保留首次出现顺序。
    /// </summary>
    /// <param name="text">多行文本。</param>
    /// <param name="trimLines">是否先 trim 每行。</param>
    /// <param name="ignoreEmptyLines">是否去掉空行。</param>
    /// <param name="ignoreCase">是否忽略大小写。</param>
    /// <param name="keepOrder">是否保留首次出现顺序。</param>
    /// <returns>处理后的文本与状态提示。</returns>
    public static Result<TextLinesOperationResult> Deduplicate(
        string? text, bool trimLines, bool ignoreEmptyLines, bool ignoreCase, bool keepOrder)
    {
        var lines = PrepareLines(text ?? string.Empty, trimLines, ignoreEmptyLines);
        var comparer = ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        List<string> result;
        if (keepOrder)
        {
            result = new List<string>(lines.Count);
            var seen = new HashSet<string>(comparer);
            foreach (var line in lines)
            {
                if (seen.Add(line))
                    result.Add(line);
            }
        }
        else
        {
            result = lines.Distinct(comparer).ToList();
        }

        return Result<TextLinesOperationResult>.Ok(new TextLinesOperationResult(
            JoinLines(result),
            $"已去重 {lines.Count - result.Count} 行。"));
    }

    /// <summary>
    /// 功能作用：多行文本按字典序升序排序。
    /// </summary>
    /// <param name="text">多行文本。</param>
    /// <param name="trimLines">是否先 trim 每行。</param>
    /// <param name="ignoreEmptyLines">是否去掉空行。</param>
    /// <param name="ignoreCase">是否忽略大小写。</param>
    /// <returns>处理后的文本与状态提示。</returns>
    public static Result<TextLinesOperationResult> SortAsc(string? text, bool trimLines, bool ignoreEmptyLines, bool ignoreCase)
    {
        var lines = PrepareLines(text ?? string.Empty, trimLines, ignoreEmptyLines);
        var comparer = ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        lines.Sort(comparer);
        return Result<TextLinesOperationResult>.Ok(new TextLinesOperationResult(JoinLines(lines), "已按升序排序。"));
    }

    /// <summary>
    /// 功能作用：多行文本按字典序降序排序。
    /// </summary>
    /// <param name="text">多行文本。</param>
    /// <param name="trimLines">是否先 trim 每行。</param>
    /// <param name="ignoreEmptyLines">是否去掉空行。</param>
    /// <param name="ignoreCase">是否忽略大小写。</param>
    /// <returns>处理后的文本与状态提示。</returns>
    public static Result<TextLinesOperationResult> SortDesc(string? text, bool trimLines, bool ignoreEmptyLines, bool ignoreCase)
    {
        var lines = PrepareLines(text ?? string.Empty, trimLines, ignoreEmptyLines);
        var comparer = ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        lines.Sort(comparer);
        lines.Reverse();
        return Result<TextLinesOperationResult>.Ok(new TextLinesOperationResult(JoinLines(lines), "已按降序排序。"));
    }

    /// <summary>
    /// 功能作用：移除所有空白行。
    /// </summary>
    /// <param name="text">多行文本。</param>
    /// <param name="trimLines">是否先 trim 每行。</param>
    /// <returns>处理后的文本与状态提示。</returns>
    public static Result<TextLinesOperationResult> RemoveEmptyLines(string? text, bool trimLines)
    {
        var lines = PrepareLines(text ?? string.Empty, trimLines, removeEmpty: true);
        return Result<TextLinesOperationResult>.Ok(new TextLinesOperationResult(JoinLines(lines), "已移除空行。"));
    }

    /// <summary>
    /// 功能作用：裁剪每行首尾空白（保留空行）。
    /// </summary>
    /// <param name="text">多行文本。</param>
    /// <returns>处理后的文本与状态提示。</returns>
    public static Result<TextLinesOperationResult> TrimOnly(string? text)
    {
        var lines = PrepareLines(text ?? string.Empty, applyTrim: true, removeEmpty: false);
        return Result<TextLinesOperationResult>.Ok(new TextLinesOperationResult(JoinLines(lines), "已裁剪行首尾空白。"));
    }

    /// <summary>
    /// 功能作用：把超过 <paramref name="maxChars"/> 的行按 UTF-16 安全边界折成多行；优先在空白或标点后断开。
    /// 输入：多行文本与单行最大 UTF-16 码元数。
    /// 输出：折行后的文本（统一 <c>\n</c>）；不改变短行；空输入返回空串。
    /// </summary>
    public static string WrapLongLines(string? text, int maxChars)
    {
        if (string.IsNullOrEmpty(text))
            return text ?? string.Empty;

        var limit = Math.Max(1, maxChars);
        var lines = SplitLines(text);
        var trailingNewline = text.EndsWith('\n') || text.EndsWith('\r');
        var take = trailingNewline && lines.Count > 0 && lines[^1].Length == 0
            ? lines.Count - 1
            : lines.Count;

        var output = new List<string>(take);
        for (var i = 0; i < take; i++)
            AppendWrappedLine(output, lines[i], limit);

        var joined = output.Count == 0 ? string.Empty : string.Join('\n', output);
        return trailingNewline ? joined + "\n" : joined;
    }

    /// <summary>
    /// 功能作用：把长度限制收到合法 UTF-16 边界（不切断代理对）。
    /// 输入：文本与期望码元数。
    /// 输出：0 到 <paramref name="text"/>.Length 之间、不落在高位代理之后的长度。
    /// </summary>
    public static int AdjustUtf16Length(string text, int length)
    {
        ArgumentNullException.ThrowIfNull(text);
        var cut = Math.Clamp(length, 0, text.Length);
        if (cut > 0 && cut < text.Length && char.IsHighSurrogate(text[cut - 1]))
            cut--;

        return cut;
    }

    /// <summary>
    /// 功能作用：按 UTF-16 安全边界截到最多 <paramref name="maxLength"/> 码元；不添加省略号。
    /// </summary>
    public static string ClipUtf16(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text) || maxLength <= 0)
            return string.Empty;
        if (text.Length <= maxLength)
            return text;

        return text[..AdjustUtf16Length(text, maxLength)];
    }

    /// <summary>
    /// 按选项预处理行列表（可选 trim 与去空行）。
    /// </summary>
    private static List<string> PrepareLines(string text, bool applyTrim, bool removeEmpty)
    {
        var lines = SplitLines(text);
        var list = new List<string>(lines.Count);
        foreach (var line in lines)
        {
            var value = applyTrim ? line.Trim() : line;
            if (removeEmpty && string.IsNullOrWhiteSpace(value))
                continue;

            list.Add(value);
        }

        return list;
    }

    /// <summary>
    /// 用系统换行符连接行列表；空列表返回空字符串。
    /// </summary>
    private static string JoinLines(IReadOnlyCollection<string> lines) =>
        lines.Count == 0 ? string.Empty : string.Join(Environment.NewLine, lines);

    /// <summary>
    /// 单趟识别 \r\n、\r、\n 拆分为行列表（免去两次全文 Replace 中间分配）。
    /// </summary>
    private static List<string> SplitLines(string text)
    {
        if (string.IsNullOrEmpty(text))
            return new List<string>();

        var lines = new List<string>();
        var lineStart = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '\r' or '\n')
            {
                lines.Add(text.Substring(lineStart, i - lineStart));
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                lineStart = i + 1;
            }
        }

        lines.Add(text.Substring(lineStart));
        return lines;
    }

    /// <summary>
    /// 将单行按上限折成若干段并追加到 <paramref name="output"/>。
    /// </summary>
    private static void AppendWrappedLine(List<string> output, string line, int maxChars)
    {
        if (line.Length <= maxChars)
        {
            output.Add(line);
            return;
        }

        var start = 0;
        while (start < line.Length)
        {
            var remaining = line.Length - start;
            if (remaining <= maxChars)
            {
                output.Add(line[start..]);
                return;
            }

            var take = FindWrapLength(line.AsSpan(start), maxChars);
            if (take <= 0)
                take = NextUtf16Unit(line, start);

            output.Add(line.Substring(start, take));
            start += take;
        }
    }

    /// <summary>
    /// 在窗口内找折行长度：先 UTF-16 夹紧，再尽量回退到空白/标点之后。
    /// </summary>
    private static int FindWrapLength(ReadOnlySpan<char> window, int maxChars)
    {
        var limit = Math.Min(maxChars, window.Length);
        if (limit > 0 && limit < window.Length && char.IsHighSurrogate(window[limit - 1]))
            limit--;

        if (limit <= 0)
            return NextUtf16Unit(window);

        if (limit >= window.Length)
            return window.Length;

        var minKeep = Math.Max(1, limit / 4);
        for (var i = limit; i >= minKeep; i--)
        {
            if (i < window.Length && char.IsLowSurrogate(window[i]) && i > 0 && char.IsHighSurrogate(window[i - 1]))
                continue;
            if (IsSoftWrapBreak(window[i - 1]))
                return i;
        }

        return limit;
    }

    private static int NextUtf16Unit(string text, int index)
    {
        if (index >= text.Length)
            return 0;
        if (index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1]))
            return 2;
        return 1;
    }

    private static int NextUtf16Unit(ReadOnlySpan<char> window)
    {
        if (window.Length == 0)
            return 0;
        if (window.Length >= 2 && char.IsHighSurrogate(window[0]) && char.IsLowSurrogate(window[1]))
            return 2;
        return 1;
    }

    private static bool IsSoftWrapBreak(char c) =>
        char.IsWhiteSpace(c) || char.IsPunctuation(c);

    /// <summary>
    /// 按 Unicode 字母/数字类别统计单词数（支持中英文与数字混排，零分配计数）。
    /// </summary>
    private static int CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        return WordTokenRegex().Count(text);
    }
}
