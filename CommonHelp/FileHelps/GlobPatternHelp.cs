using System.Text;
using System.Text.RegularExpressions;

namespace CommonHelp.FileHelps;

/// <summary>
/// 功能职责：DSH / ripgrep 风格 glob（无 <c>/</c> 时按任意深度文件名匹配、<c>**</c>、<c>{a,b}</c>）。
/// 不负责遍历磁盘、不负责 gitignore。
/// 方法群组：解析与匹配、目录剪枝、include 校验、VCS 目录名。
/// </summary>
public sealed class GlobPatternHelp
{
    /// <summary>ripgrep glob 发现时排除的 VCS 元数据目录名。</summary>
    public static readonly IReadOnlyList<string> VcsDirectoryNames =
        [".git", ".svn", ".hg", ".bzr", ".jj", ".sl"];

    private static readonly HashSet<string> VcsNames = new(VcsDirectoryNames, StringComparer.OrdinalIgnoreCase);

    private readonly Regex[] _pathRegexes;
    private readonly string[] _expanded;
    private readonly bool _ignoreCase;

    private GlobPatternHelp(Regex[] pathRegexes, string[] expanded, bool basenameOnly, bool ignoreCase)
    {
        _pathRegexes = pathRegexes;
        _expanded = expanded;
        BasenameOnly = basenameOnly;
        _ignoreCase = ignoreCase;
    }

    /// <summary>pattern 不含 <c>/</c> 时为 true：按文件名在任意深度匹配。</summary>
    public bool BasenameOnly { get; }

    /// <summary>
    /// 功能作用：编译 glob。无 <c>/</c> 的 pattern 匹配任意深度文件名（<c>*</c> / <c>*.cs</c> 搜整棵树）。
    /// </summary>
    /// <param name="pattern">glob 文本。</param>
    /// <param name="ignoreCase">是否忽略大小写（Windows 默认应 true）。</param>
    /// <returns>可重复使用的匹配器。</returns>
    public static GlobPatternHelp Parse(string pattern, bool ignoreCase)
    {
        if (pattern.Trim().Length == 0)
            throw new ArgumentException("pattern 不能为空。", nameof(pattern));

        var basenameOnly = !pattern.Contains('/');
        var expanded = ExpandBraces(pattern);
        if (expanded.Count == 0)
            expanded.Add(pattern);

        var options = RegexOptions.CultureInvariant | RegexOptions.Compiled;
        if (ignoreCase)
            options |= RegexOptions.IgnoreCase;

        var regexes = new Regex[expanded.Count];
        for (var i = 0; i < expanded.Count; i++)
        {
            var regexText = GlobToRegex(expanded[i], basenameOnly);
            regexes[i] = new Regex(regexText, options, TimeSpan.FromSeconds(2));
        }

        return new GlobPatternHelp(regexes, [.. expanded], basenameOnly, ignoreCase);
    }

    /// <summary>
    /// 功能作用：校验 DSH grep 的 include——必须是单个正向 glob；空白、逗号列表、<c>!</c> 取反拒绝。花括号内逗号合法。
    /// </summary>
    /// <param name="include">调用方已判定非 null；空字符串应在调用前当作省略。</param>
    public static void ValidateInclude(string include)
    {
        if (include.Trim().Length == 0)
            throw new ArgumentException("include 非空时必须是一个 glob。", nameof(include));
        if (include.StartsWith('!'))
            throw new ArgumentException("include 必须是正向 glob，不支持 ! 取反。", nameof(include));

        var braceDepth = 0;
        foreach (var character in include)
        {
            if (character == '{')
                braceDepth++;
            else if (character == '}')
                braceDepth = Math.Max(0, braceDepth - 1);
            else if (character == ',' && braceDepth == 0)
                throw new ArgumentException("include 只能是一个 glob，不能用逗号列表（请用 {a,b}）。", nameof(include));
        }
    }

    /// <summary>
    /// 功能作用：目录名是否为 VCS 元数据（.git / .svn / .hg / .bzr / .jj / .sl）。
    /// </summary>
    public static bool IsVcsDirectoryName(ReadOnlySpan<char> name) =>
        VcsNames.Contains(name.ToString());

    /// <summary>
    /// 功能作用：相对工作区的 POSIX 路径（正斜杠、无前导 <c>./</c>）是否命中 glob。
    /// </summary>
    public bool IsMatch(string relativePosixPath)
    {
        if (string.IsNullOrEmpty(relativePosixPath))
            return false;

        var normalized = relativePosixPath.Replace('\\', '/').TrimStart('/');
        foreach (var regex in _pathRegexes)
        {
            try
            {
                if (regex.IsMatch(normalized))
                    return true;
            }
            catch (RegexMatchTimeoutException)
            {
                // 跳过该备选式
            }
        }

        return false;
    }

    /// <summary>
    /// 功能作用：进入该相对目录是否还可能命中文件。basename-only 恒为 true（调用方仍须自己跳过 VCS）。
    /// </summary>
    public bool ShouldRecurseInto(string relativeDirPosix)
    {
        if (BasenameOnly)
            return true;
        if (string.IsNullOrEmpty(relativeDirPosix))
            return true;

        var dirSegments = relativeDirPosix.Replace('\\', '/').Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var glob in _expanded)
        {
            if (DirectoryCanLeadToMatch(dirSegments, glob, _ignoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 功能作用：展开 <c>{a,b}</c> 花括号（可嵌套）。无花括号时返回原串。
    /// </summary>
    internal static List<string> ExpandBraces(string pattern)
    {
        var results = new List<string>();
        ExpandBracesCore(pattern, 0, new StringBuilder(), results);
        return results;
    }

    private static void ExpandBracesCore(string pattern, int index, StringBuilder prefix, List<string> results)
    {
        var brace = pattern.IndexOf('{', index);
        if (brace < 0)
        {
            prefix.Append(pattern.AsSpan(index));
            results.Add(prefix.ToString());
            return;
        }

        prefix.Append(pattern.AsSpan(index, brace - index));
        var close = FindMatchingBrace(pattern, brace);
        if (close < 0)
        {
            prefix.Append(pattern.AsSpan(brace));
            results.Add(prefix.ToString());
            return;
        }

        var inner = pattern.Substring(brace + 1, close - brace - 1);
        var alternatives = SplitTopLevel(inner);
        var savedLength = prefix.Length;
        foreach (var alternative in alternatives)
        {
            prefix.Length = savedLength;
            prefix.Append(alternative);
            ExpandBracesCore(pattern, close + 1, prefix, results);
        }
    }

    private static int FindMatchingBrace(string pattern, int openIndex)
    {
        var depth = 0;
        for (var i = openIndex; i < pattern.Length; i++)
        {
            if (pattern[i] == '{')
                depth++;
            else if (pattern[i] == '}')
            {
                depth--;
                if (depth == 0)
                    return i;
            }
        }

        return -1;
    }

    private static List<string> SplitTopLevel(string inner)
    {
        var parts = new List<string>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i < inner.Length; i++)
        {
            var c = inner[i];
            if (c == '{')
                depth++;
            else if (c == '}')
                depth = Math.Max(0, depth - 1);
            else if (c == ',' && depth == 0)
            {
                parts.Add(inner[start..i]);
                start = i + 1;
            }
        }

        parts.Add(inner[start..]);
        return parts;
    }

    private static string GlobToRegex(string glob, bool basenameOnly)
    {
        var sb = new StringBuilder(glob.Length * 2 + 16);
        sb.Append('^');
        if (basenameOnly)
            sb.Append("(?:.*/)?");

        for (var i = 0; i < glob.Length; i++)
        {
            var c = glob[i];
            if (c == '*' && i + 1 < glob.Length && glob[i + 1] == '*')
            {
                i++;
                var slashAfter = i + 1 < glob.Length && glob[i + 1] == '/';
                if (slashAfter)
                {
                    i++;
                    sb.Append("(?:.*/)?");
                }
                else
                {
                    sb.Append(".*");
                }

                continue;
            }

            switch (c)
            {
                case '*':
                    sb.Append("[^/]*");
                    break;
                case '?':
                    sb.Append("[^/]");
                    break;
                case '[':
                    var close = glob.IndexOf(']', i + 1);
                    if (close > i)
                    {
                        sb.Append(glob, i, close - i + 1);
                        i = close;
                    }
                    else
                    {
                        sb.Append("\\[");
                    }

                    break;
                default:
                    if (NeedsRegexEscape(c))
                        sb.Append('\\');
                    sb.Append(c);
                    break;
            }
        }

        sb.Append('$');
        return sb.ToString();
    }

    private static bool NeedsRegexEscape(char c) =>
        c is '.' or '$' or '^' or '{' or '}' or '(' or ')' or '+' or '|' or '\\';

    private static bool DirectoryCanLeadToMatch(string[] dirSegments, string glob, bool ignoreCase)
    {
        var globSegments = glob.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (globSegments.Length == 0)
            return true;

        var globDir = globSegments.Length == 1 ? [] : globSegments[..^1];
        return MatchDirPrefix(dirSegments, 0, globDir, 0, ignoreCase);
    }

    private static bool MatchDirPrefix(string[] dir, int di, string[] globDir, int gi, bool ignoreCase)
    {
        while (gi < globDir.Length)
        {
            if (globDir[gi] == "**")
            {
                if (gi == globDir.Length - 1)
                    return true;
                if (MatchDirPrefix(dir, di, globDir, gi + 1, ignoreCase))
                    return true;
                if (di >= dir.Length)
                    return true;
                return MatchDirPrefix(dir, di + 1, globDir, gi, ignoreCase);
            }

            if (di >= dir.Length)
                return true;

            if (!SegmentMatches(dir[di], globDir[gi], ignoreCase))
                return false;
            di++;
            gi++;
        }

        if (di >= dir.Length)
            return true;

        for (var i = 0; i < globDir.Length; i++)
        {
            if (globDir[i] == "**")
                return true;
        }

        return false;
    }

    private static bool SegmentMatches(string segment, string globSegment, bool ignoreCase)
    {
        if (globSegment == "**")
            return true;
        if (globSegment is "*" or "?")
            return globSegment == "*" || segment.Length == 1;

        var options = RegexOptions.CultureInvariant | RegexOptions.Compiled;
        if (ignoreCase)
            options |= RegexOptions.IgnoreCase;
        var regex = new Regex(GlobToRegex(globSegment, basenameOnly: false), options, TimeSpan.FromSeconds(1));
        return regex.IsMatch(segment);
    }
}
