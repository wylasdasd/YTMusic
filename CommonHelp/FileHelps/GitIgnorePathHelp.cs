namespace CommonHelp.FileHelps;

/// <summary>
/// 功能职责：工作区 .gitignore 的简化匹配（grep 内容搜使用；glob 发现不使用）。
/// 方法群组：加载规则、判断相对路径是否忽略、追加 AIRouter 产物忽略规则。
/// </summary>
public static class GitIgnorePathHelp
{
    /// <summary>
    /// 功能作用：读取工作区根目录 .gitignore 规则行（不含注释与空行）。
    /// </summary>
    public static IReadOnlyList<string> LoadIgnorePatterns(string workspaceRoot)
    {
        var path = Path.Combine(workspaceRoot, ".gitignore");
        if (!File.Exists(path))
            return [];

        return File.ReadAllLines(path)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToArray();
    }

    /// <summary>
    /// 功能作用：判断相对工作区的路径是否被给定 ignore 规则命中（简化 glob，非完整 git 语义）。
    /// </summary>
    public static bool IsIgnored(string relativePath, IReadOnlyList<string> patterns)
    {
        if (patterns.Count == 0)
            return false;

        var normalized = relativePath.Replace('\\', '/').TrimStart('/');
        foreach (var raw in patterns)
        {
            var pattern = raw.Trim();
            if (pattern.Length == 0)
                continue;

            if (pattern.StartsWith('/'))
            {
                pattern = pattern.TrimStart('/');
                if (MatchesPattern(normalized, pattern))
                    return true;
                continue;
            }

            if (pattern.Contains('/'))
            {
                if (MatchesPattern(normalized, pattern))
                    return true;
                continue;
            }

            if (MatchesFileNameOrSegment(normalized, pattern))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 功能作用：确保工作区 .gitignore 忽略 AIRouter 本地产物目录（检查点、命令日志等）。
    /// </summary>
    /// <param name="workspaceRoot">工作区根目录。</param>
    /// <remarks>已存在等价规则时不改写；无 .gitignore 时新建。同步方法。</remarks>
    public static void EnsureAirouterArtifactsIgnored(string workspaceRoot)
    {
        if (string.IsNullOrWhiteSpace(workspaceRoot))
            return;

        var root = Path.GetFullPath(workspaceRoot);
        if (!Directory.Exists(root))
            return;

        var patterns = LoadIgnorePatterns(root);
        if (IsIgnored(".airouter/edit-checkpoints/session/meta.json", patterns)
            && IsIgnored(".airouter/tool-logs/run.log", patterns))
            return;

        var gitignorePath = Path.Combine(root, ".gitignore");
        const string block = """

            # AIRouter local artifacts (edit checkpoints, command logs)
            .airouter

            """;
        if (File.Exists(gitignorePath))
            File.AppendAllText(gitignorePath, block);
        else
            File.WriteAllText(gitignorePath, block.TrimStart() + Environment.NewLine);
    }

    private static bool MatchesFileNameOrSegment(string normalizedPath, string pattern)
    {
        var segments = normalizedPath.Split('/');
        if (segments.Any(segment => MatchesPattern(segment, pattern)))
            return true;

        return MatchesPattern(Path.GetFileName(normalizedPath), pattern);
    }

    private static bool MatchesPattern(string text, string glob)
    {
        if (glob.EndsWith('/'))
            glob = glob.TrimEnd('/');

        if (glob.Contains('*') || glob.Contains('?'))
        {
            var regex = "^" + System.Text.RegularExpressions.Regex.Escape(glob)
                .Replace("\\*", ".*")
                .Replace("\\?", ".") + "$";
            return System.Text.RegularExpressions.Regex.IsMatch(
                text,
                regex,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        }

        return text.Equals(glob, StringComparison.OrdinalIgnoreCase)
               || text.EndsWith('/' + glob, StringComparison.OrdinalIgnoreCase);
    }
}
