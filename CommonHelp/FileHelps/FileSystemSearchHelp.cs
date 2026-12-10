using System.Collections.Concurrent;
using System.IO.Enumeration;
using System.Text;
using System.Text.RegularExpressions;

namespace CommonHelp.FileHelps;

/// <summary>
/// 功能职责：用 <see cref="FileSystemEnumerable{TResult}"/> 惰性枚举 + 并行行扫描做 glob / grep。
/// 不负责工作区沙箱、gitignore、工具回喂格式。
/// 方法群组：枚举文件、并行内容搜索、行预览截断、默认上限。
/// </summary>
public static class FileSystemSearchHelp
{
    /// <summary>DSH glob 默认内联条数。</summary>
    public const int DefaultGlobMaxResults = 100;

    /// <summary>DSH grep 默认内联命中数。</summary>
    public const int DefaultGrepMaxMatches = 250;

    /// <summary>DSH grep 单行预览默认字节上限（按 UTF-8 边界截断）。</summary>
    public const int DefaultGrepMaxLineBytes = 2000;

    /// <summary>DSH 搜索默认超时（毫秒）。</summary>
    public const int DefaultTimeoutMs = 30_000;

    /// <summary>
    /// 功能作用：按 glob 与回调过滤递归枚举文件（跟随目录、不跟随 reparse point）。
    /// </summary>
    /// <param name="enumerationRoot">枚举根的绝对路径。</param>
    /// <param name="workspaceRoot">用于计算相对路径的工作区根。</param>
    /// <param name="matcher">为 null 时不过滤文件名；否则只收命中 glob 的文件。</param>
    /// <param name="settings">隐藏文件、剪枝与跳过回调。</param>
    /// <param name="cancellationToken">取消枚举。</param>
    /// <returns>命中文件列表（未排序）。</returns>
    public static List<FileSearchHit> EnumerateFiles(
        string enumerationRoot,
        string workspaceRoot,
        GlobPatternHelp? matcher,
        FileEnumerateSettings settings,
        CancellationToken cancellationToken = default)
    {
        var hits = new List<FileSearchHit>();
        foreach (var hit in CreateEnumerable(enumerationRoot, workspaceRoot, matcher, settings))
        {
            cancellationToken.ThrowIfCancellationRequested();
            hits.Add(hit);
        }

        return hits;
    }

    /// <summary>
    /// 功能作用：对已枚举文件并行做正则行匹配。跳过超大文件与含 NUL 的二进制；单行预览按 UTF-8 字节截断。
    /// </summary>
    /// <param name="files">待扫文件。</param>
    /// <param name="pattern">.NET 正则（空白合法；空串由调用方拒绝）。</param>
    /// <param name="caseSensitive">是否区分大小写。</param>
    /// <param name="maxLineBytes">单行预览字节上限。</param>
    /// <param name="maxFileBytes">超过则跳过该文件；小于等于 0 表示不限制。</param>
    /// <param name="cancellationToken">取消扫描。</param>
    /// <returns>命中行（按相对路径、行号排序）。</returns>
    public static List<FileGrepMatch> GrepFiles(
        IReadOnlyList<FileSearchHit> files,
        string pattern,
        bool caseSensitive,
        int maxLineBytes = DefaultGrepMaxLineBytes,
        long maxFileBytes = 0,
        CancellationToken cancellationToken = default)
    {
        var options = RegexOptions.CultureInvariant | RegexOptions.Compiled;
        if (!caseSensitive)
            options |= RegexOptions.IgnoreCase;

        _ = new Regex(pattern, options, TimeSpan.FromSeconds(2));

        var bag = new ConcurrentBag<FileGrepMatch>();
        var previewLimit = maxLineBytes <= 0 ? DefaultGrepMaxLineBytes : maxLineBytes;
        var parallelOptions = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount)
        };

        using var regexLocal = new ThreadLocal<Regex>(
            () => new Regex(pattern, options, TimeSpan.FromSeconds(2)));

        Parallel.ForEach(files, parallelOptions, file =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (maxFileBytes > 0)
            {
                try
                {
                    if (new FileInfo(file.FullPath).Length > maxFileBytes)
                        return;
                }
                catch (IOException)
                {
                    return;
                }
                catch (UnauthorizedAccessException)
                {
                    return;
                }
            }

            ScanFile(file, regexLocal.Value!, previewLimit, bag, cancellationToken);
        });

        var results = bag.ToList();
        results.Sort(static (left, right) =>
        {
            var path = string.CompareOrdinal(left.RelativePosix, right.RelativePosix);
            return path != 0 ? path : left.LineNumber.CompareTo(right.LineNumber);
        });
        return results;
    }

    /// <summary>
    /// 功能作用：按 UTF-8 码点边界截断一行，使字节数不超过 <paramref name="maxBytes"/>。
    /// </summary>
    public static string PreviewLine(string line, int maxBytes)
    {
        if (string.IsNullOrEmpty(line) || maxBytes <= 0)
            return line;

        var utf8 = Encoding.UTF8;
        if (utf8.GetByteCount(line) <= maxBytes)
            return line.TrimEnd('\r');

        var byteCount = 0;
        var charCount = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            var n = Utf8ByteCount(rune);
            if (byteCount + n > maxBytes)
                break;
            byteCount += n;
            charCount += rune.Utf16SequenceLength;
        }

        return line[..charCount].TrimEnd('\r');
    }

    private static FileSystemEnumerable<FileSearchHit> CreateEnumerable(
        string enumerationRoot,
        string workspaceRoot,
        GlobPatternHelp? matcher,
        FileEnumerateSettings settings)
    {
        var root = Path.GetFullPath(enumerationRoot);
        var workspace = Path.GetFullPath(workspaceRoot);
        var includeHidden = settings.IncludeHidden;
        var attributesToSkip = FileAttributes.ReparsePoint;
        if (!includeHidden)
            attributesToSkip |= FileAttributes.Hidden | FileAttributes.System;

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
            AttributesToSkip = attributesToSkip,
            BufferSize = 16 * 1024
        };

        return new FileSystemEnumerable<FileSearchHit>(
            root,
            (ref FileSystemEntry entry) =>
            {
                var full = entry.ToFullPath();
                var relative = Path.GetRelativePath(workspace, full).Replace('\\', '/');
                return new FileSearchHit(full, relative, entry.LastWriteTimeUtc);
            },
            options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) =>
            {
                if (entry.IsDirectory)
                    return false;
                if (!includeHidden && StartsWithDot(entry.FileName))
                    return false;

                var full = entry.ToFullPath();
                var relative = Path.GetRelativePath(workspace, full).Replace('\\', '/');
                if (settings.ShouldSkipFile is not null && settings.ShouldSkipFile(relative, entry.FileName.ToString()))
                    return false;
                return matcher is null || matcher.IsMatch(relative);
            },
            ShouldRecursePredicate = (ref FileSystemEntry entry) =>
            {
                if (GlobPatternHelp.IsVcsDirectoryName(entry.FileName))
                    return false;
                if (!includeHidden && StartsWithDot(entry.FileName))
                    return false;

                var full = entry.ToFullPath();
                var relative = Path.GetRelativePath(workspace, full).Replace('\\', '/');
                if (settings.ShouldSkipDirectory is not null && settings.ShouldSkipDirectory(relative, entry.FileName.ToString()))
                    return false;
                return matcher is null || matcher.ShouldRecurseInto(relative);
            }
        };
    }

    private static bool StartsWithDot(ReadOnlySpan<char> name) =>
        name.Length > 0 && name[0] == '.';

    private static void ScanFile(
        FileSearchHit file,
        Regex regex,
        int maxLineBytes,
        ConcurrentBag<FileGrepMatch> bag,
        CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(
                file.FullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                64 * 1024,
                FileOptions.SequentialScan);

            var head = new byte[4096];
            var read = stream.Read(head, 0, head.Length);
            if (ContainsNul(head, read))
                return;

            stream.Position = 0;
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 64 * 1024, leaveOpen: false);
            var lineNumber = 0;
            while (reader.ReadLine() is { } line)
            {
                cancellationToken.ThrowIfCancellationRequested();
                lineNumber++;
                try
                {
                    if (!regex.IsMatch(line))
                        continue;
                }
                catch (RegexMatchTimeoutException)
                {
                    continue;
                }

                bag.Add(new FileGrepMatch(file.RelativePosix, lineNumber, PreviewLine(line, maxLineBytes)));
            }
        }
        catch (IOException)
        {
            // 跳过不可读文件
        }
        catch (UnauthorizedAccessException)
        {
            // 跳过无权限文件
        }
    }

    private static int Utf8ByteCount(Rune rune) => rune.Value switch
    {
        <= 0x7F => 1,
        <= 0x7FF => 2,
        <= 0xFFFF => 3,
        _ => 4
    };

    private static bool ContainsNul(byte[] buffer, int length)
    {
        for (var i = 0; i < length; i++)
        {
            if (buffer[i] == 0)
                return true;
        }

        return false;
    }
}

/// <summary>一次文件枚举命中：绝对路径、工作区相对 POSIX 路径、修改时间。</summary>
public readonly record struct FileSearchHit(string FullPath, string RelativePosix, DateTimeOffset LastWriteTimeUtc);

/// <summary>一次内容搜索命中：相对路径、行号、预览文本。</summary>
public readonly record struct FileGrepMatch(string RelativePosix, int LineNumber, string Line);

/// <summary>
/// 功能职责：<see cref="FileSystemSearchHelp.EnumerateFiles"/> 的遍历开关与剪枝回调。
/// </summary>
public sealed class FileEnumerateSettings
{
    /// <summary>true 时包含隐藏文件与点目录（DSH glob）；false 时跳过（DSH grep 默认）。</summary>
    public bool IncludeHidden { get; init; }

    /// <summary>跳过目录：相对 POSIX 路径与目录名。返回 true 则不进入。</summary>
    public Func<string, string, bool>? ShouldSkipDirectory { get; init; }

    /// <summary>跳过文件：相对 POSIX 路径与文件名。返回 true 则不收入。</summary>
    public Func<string, string, bool>? ShouldSkipFile { get; init; }
}
