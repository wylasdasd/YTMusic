namespace AIRouter.Tools.Coding;

/// <summary>工作区文本分块：相对路径、起止行号与用于 embed 的正文。</summary>
public sealed record WorkspaceTextChunk(string RelativePath, int StartLine, int EndLine, string Text);

/// <summary>
/// 功能职责：把工作区文本文件切成带行号的块，供语义索引 embed。无 IO。
/// 方法群组：按行分块（字符上限 + 行重叠）。
/// </summary>
public static class WorkspaceTextChunker
{
    public const int DefaultMaxChunkCharacters = 2000;
    public const int DefaultOverlapLines = 8;

    /// <summary>
    /// 功能作用：将文件全文按行切分为多个 chunk；小文件通常只产生一块。
    /// </summary>
    /// <param name="relativePath">工作区相对路径（写入 chunk 元数据）。</param>
    /// <param name="content">文件 UTF-8 文本。</param>
    /// <param name="maxChunkCharacters">单块字符上限。</param>
    /// <param name="overlapLines">相邻块共享的行数。</param>
    public static IReadOnlyList<WorkspaceTextChunk> Chunk(
        string relativePath,
        string content,
        int maxChunkCharacters = DefaultMaxChunkCharacters,
        int overlapLines = DefaultOverlapLines)
    {
        if (string.IsNullOrEmpty(content))
            return [];

        maxChunkCharacters = Math.Clamp(maxChunkCharacters, 200, 8000);
        overlapLines = Math.Clamp(overlapLines, 0, 40);

        var lines = content.Split('\n');
        if (lines.Length == 0)
            return [];

        var chunks = new List<WorkspaceTextChunk>();
        var start = 0;
        while (start < lines.Length)
        {
            var end = start;
            var length = 0;
            while (end < lines.Length)
            {
                var lineLen = lines[end].Length + (end > start ? 1 : 0);
                if (end > start && length + lineLen > maxChunkCharacters)
                    break;
                length += lineLen;
                end++;
            }

            if (end <= start)
                end = start + 1;

            var text = string.Join('\n', lines[start..end]);
            chunks.Add(new WorkspaceTextChunk(
                relativePath.Replace('\\', '/'),
                start + 1,
                end,
                text));

            if (end >= lines.Length)
                break;

            start = Math.Max(start + 1, end - overlapLines);
        }

        return chunks;
    }
}
