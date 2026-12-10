namespace CommonHelp.FileHelps;

/// <summary>
/// 功能职责：解析并应用 Cline 风格 SEARCH/REPLACE 块（<<<<<<< SEARCH … ======= … >>>>>>> REPLACE）。
/// 方法群组：解析、单块匹配、多块顺序应用。
/// </summary>
public static class SearchReplaceBlockHelp
{
    /// <summary>SEARCH 段起始标记（整行）。</summary>
    public const string SearchMarker = "<<<<<<< SEARCH";

    /// <summary>SEARCH 与 REPLACE 之间的分隔行。</summary>
    public const string DividerMarker = "=======";

    /// <summary>REPLACE 段结束标记（整行）。</summary>
    public const string ReplaceMarker = ">>>>>>> REPLACE";

    /// <summary>一块 SEARCH/REPLACE。</summary>
    public sealed record Block(string Search, string Replace);

    /// <summary>
    /// 功能作用：从 diff 文本解析全部 SEARCH/REPLACE 块（顺序保留）。
    /// 输入：模型传入的 diff（可含 CRLF）。
    /// 输出：成功时 blocks 非空；失败时 error 说明格式问题。
    /// </summary>
    public static bool TryParseBlocks(string diff, out IReadOnlyList<Block> blocks, out string? error)
    {
        blocks = [];
        error = null;
        if (string.IsNullOrWhiteSpace(diff))
        {
            error = "diff 不能为空。";
            return false;
        }

        var text = diff.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var lines = text.Split('\n');
        var list = new List<Block>();
        for (var i = 0; i < lines.Length;)
        {
            while (i < lines.Length && lines[i] != SearchMarker)
            {
                var line = lines[i].Trim();
                if (line.Length > 0 && !line.StartsWith("```", StringComparison.Ordinal))
                {
                    error = $"diff 块外存在无效内容（第 {i + 1} 行）：请仅输出 <<<<<<< SEARCH / ======= / >>>>>>> REPLACE 块。";
                    return false;
                }
                i++;
            }
            if (i >= lines.Length)
                break;

            i++;
            var searchLines = new List<string>();
            while (i < lines.Length && lines[i] != DividerMarker)
            {
                if (lines[i] == SearchMarker)
                {
                    error = $"第 {list.Count + 1} 个 SEARCH 块未闭合（缺少 ======= 与 >>>>>>> REPLACE）。";
                    return false;
                }
                if (lines[i] == ReplaceMarker)
                {
                    error = $"第 {list.Count + 1} 个 SEARCH 块缺少 ======= 分隔行。";
                    return false;
                }
                searchLines.Add(lines[i]);
                i++;
            }

            if (i >= lines.Length)
            {
                error = "缺少 ======= 分隔行。";
                return false;
            }

            i++;
            var replaceLines = new List<string>();
            while (i < lines.Length && lines[i] != ReplaceMarker)
            {
                if (lines[i] == SearchMarker)
                {
                    error = $"第 {list.Count + 1} 个 REPLACE 块未闭合（缺少 >>>>>>> REPLACE）。";
                    return false;
                }
                replaceLines.Add(lines[i]);
                i++;
            }

            if (i >= lines.Length)
            {
                error = "缺少 >>>>>>> REPLACE 结束行。";
                return false;
            }

            i++;
            list.Add(new Block(string.Join("\n", searchLines), string.Join("\n", replaceLines)));
        }

        if (list.Count == 0)
        {
            error = "diff 中未找到有效的 SEARCH/REPLACE 块。";
            return false;
        }

        blocks = list;
        return true;
    }

    /// <summary>
    /// 功能作用：在逻辑文本上按顺序应用全部块；每块 SEARCH 须在当刻全文唯一命中（严格字面量 + 换行归一化，同 TextFileEditHelp）。
    /// 输入：fileLogicalText 会被就地更新；blocks 按文件顺序。
    /// 输出：失败时 blockIndex 为 0-based 块号，reason 为 not_found | not_unique 等。
    /// </summary>
    public static bool TryApplyBlocks(
        ref string fileLogicalText,
        IReadOnlyList<Block> blocks,
        out int blockIndex,
        out string? reason,
        out string? diagnostic)
    {
        blockIndex = 0;
        reason = null;
        diagnostic = null;

        for (var i = 0; i < blocks.Count; i++)
        {
            blockIndex = i;
            var block = blocks[i];
            if (string.IsNullOrEmpty(block.Search))
            {
                reason = "empty_search";
                diagnostic = "SEARCH 段不能为空。";
                return false;
            }

            if (!TextFileEditHelp.TryFindUniqueMatch(
                    fileLogicalText,
                    block.Search,
                    out var start,
                    out var length,
                    out var failure,
                    out var near))
            {
                reason = failure switch
                {
                    TextFileEditHelp.TextMatchFailure.NotUnique => "not_unique",
                    _ => "not_found"
                };
                diagnostic = near;
                return false;
            }

            var newNormalized = block.Replace.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            fileLogicalText = string.Concat(
                fileLogicalText.AsSpan(0, start),
                newNormalized,
                fileLogicalText.AsSpan(start + length));
        }

        blockIndex = blocks.Count;
        return true;
    }

    /// <summary>
    /// 功能作用：构造仅含一块的 diff 字符串（测试与内部单块替换）。
    /// </summary>
    public static string BuildSingleBlockDiff(string search, string replace) =>
        $"{SearchMarker}\n{search}\n{DividerMarker}\n{replace}\n{ReplaceMarker}";
}
