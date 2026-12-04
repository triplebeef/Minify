using System.Text;
using NUglify;
using NUglify.Css;
using NUglify.Html;
using NUglify.JavaScript;

namespace MinifyApp;

internal sealed record PlannedJob(
    string Label,
    string Input,
    string? Output,
    string? Error = null,
    bool CopyOnly = false);

internal sealed record JobResult(
    bool Ok,
    long Before = 0,
    long After = 0,
    string? Output = null,
    string? Error = null,
    bool Copied = false);

internal static class MinifyEngine
{
    private static readonly HashSet<string> SupportedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".html", ".css", ".js" };

    public static IReadOnlyList<PlannedJob> Plan(
        IReadOnlyList<string> targets,
        string? destination,
        bool copyOtherFiles = false)
    {
        var jobs = new List<PlannedJob>();
        var normalizedTargets = targets
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var useNamespace = normalizedTargets.Length > 1;
        var sourceAnchors = normalizedTargets
            .Where(target => Directory.Exists(target) || File.Exists(target))
            .Select(target => Directory.Exists(target) ? target : Path.GetDirectoryName(target)!)
            .ToArray();
        var sharedSourceRoot = sourceAnchors.Length > 1
            ? FindNearestCommonDirectory(sourceAnchors)
            : null;
        var sharedOutputRoot = sharedSourceRoot is null
            ? null
            : destination ?? Path.Combine(sharedSourceRoot, ".min");

        foreach (var target in normalizedTargets)
        {
            if (Directory.Exists(target))
            {
                PlanDirectory(
                    target,
                    destination,
                    useNamespace,
                    copyOtherFiles,
                    sharedSourceRoot,
                    sharedOutputRoot,
                    jobs);
            }
            else if (File.Exists(target))
            {
                PlanFile(target, destination, copyOtherFiles, sharedSourceRoot, sharedOutputRoot, jobs);
            }
            else
            {
                jobs.Add(new PlannedJob(Path.GetFileName(target), target, null, "Not found on disk"));
            }
        }

        return jobs
            .GroupBy(job => job.Input, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToArray();
    }

    public static async Task<JobResult> RunAsync(PlannedJob job, AppSettings settings)
    {
        if (job.Error is not null)
        {
            return new JobResult(false, Error: job.Error);
        }

        try
        {
            var output = job.Output!;
            if (Path.GetFullPath(job.Input).Equals(Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("That would overwrite the source file");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(output)!);

            if (job.CopyOnly)
            {
                File.Copy(job.Input, output, true);
                var length = new FileInfo(job.Input).Length;
                return new JobResult(true, length, length, output, Copied: true);
            }

            var source = await File.ReadAllTextAsync(job.Input, Encoding.UTF8);
            var result = Minify(job.Input, source, settings);

            if (result.HasErrors)
            {
                throw new InvalidDataException(string.Join("; ", result.Errors.Select(error => error.ToString())));
            }

            var code = Path.GetExtension(job.Input).ToLowerInvariant() switch
            {
                ".js" => TemplateMarkup.CollapseInJavaScript(result.Code),
                ".html" => TemplateMarkup.CollapseInHtml(result.Code),
                _ => result.Code
            };

            await File.WriteAllTextAsync(output, code, new UTF8Encoding(false));

            return new JobResult(
                true,
                new FileInfo(job.Input).Length,
                new FileInfo(output).Length,
                output);
        }
        catch (Exception error)
        {
            return new JobResult(false, Error: error.Message);
        }
    }

    private static UglifyResult Minify(string fileName, string source, AppSettings settings)
    {
        var jsSettings = CreateJavaScriptSettings(settings);
        var cssSettings = new CssSettings
        {
            CommentMode = settings.KeepComments ? CssComment.All : CssComment.None,
            FixIE8Fonts = settings.SupportLegacyIe,
            OutputMode = OutputMode.SingleLine
        };

        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".js" => Uglify.Js(source, fileName, jsSettings),
            ".css" => Uglify.Css(source, fileName, cssSettings, jsSettings),
            ".html" => Uglify.Html(source, new HtmlSettings
            {
                RemoveComments = !settings.KeepComments,
                JsSettings = jsSettings,
                CssSettings = cssSettings
            }, fileName),
            _ => throw new NotSupportedException($"{Path.GetExtension(fileName)} is not supported")
        };
    }

    private static CodeSettings CreateJavaScriptSettings(AppSettings settings) => new()
    {
        LocalRenaming = settings.MangleNames ? LocalRenaming.CrunchAll : LocalRenaming.KeepAll,
        PreserveFunctionNames = !settings.MangleFunctionNames,
        RemoveFunctionExpressionNames = settings.MangleFunctionNames,
        PreserveImportantComments = settings.KeepComments,
        IgnoreConditionalCompilation = !settings.SupportLegacyIe,
        MacSafariQuirks = settings.SupportLegacyIe,
        OutputMode = OutputMode.SingleLine
    };

    private static void PlanDirectory(
        string root,
        string? destination,
        bool useNamespace,
        bool copyOtherFiles,
        string? sharedSourceRoot,
        string? sharedOutputRoot,
        ICollection<PlannedJob> jobs)
    {
        var outputRoot = sharedOutputRoot ?? (destination is null
            ? Path.Combine(root, ".min")
            : useNamespace
                ? Path.Combine(destination, new DirectoryInfo(root).Name)
                : destination);
        var relativeRoot = sharedSourceRoot ?? root;
        var files = EnumerateFiles(root, copyOtherFiles, outputRoot)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (files.Length == 0)
        {
            var message = copyOtherFiles ? "No files inside" : "No HTML, CSS or JS files inside";
            jobs.Add(new PlannedJob(new DirectoryInfo(root).Name, root, null, message));
            return;
        }

        foreach (var file in files)
        {
            var labelRelative = Path.GetRelativePath(root, file);
            var outputRelative = Path.GetRelativePath(relativeRoot, file);
            jobs.Add(new PlannedJob(
                Path.Combine(new DirectoryInfo(root).Name, labelRelative),
                file,
                Path.Combine(outputRoot, outputRelative),
                CopyOnly: !SupportedExtensions.Contains(Path.GetExtension(file))));
        }
    }

    private static void PlanFile(
        string target,
        string? destination,
        bool copyOtherFiles,
        string? sharedSourceRoot,
        string? sharedOutputRoot,
        ICollection<PlannedJob> jobs)
    {
        var extension = Path.GetExtension(target);
        var isSupported = SupportedExtensions.Contains(extension);
        if (!isSupported && !copyOtherFiles)
        {
            jobs.Add(new PlannedJob(
                Path.GetFileName(target),
                target,
                null,
                $"{(extension.Length == 0 ? "No extension" : extension)} is not supported"));
            return;
        }

        var output = sharedSourceRoot is not null && sharedOutputRoot is not null
            ? Path.Combine(sharedOutputRoot, Path.GetRelativePath(sharedSourceRoot, target))
            : Path.Combine(
                destination ?? Path.Combine(Path.GetDirectoryName(target)!, ".min"),
                Path.GetFileName(target));

        jobs.Add(new PlannedJob(Path.GetFileName(target), target, output, CopyOnly: !isSupported));
    }

    private static string? FindNearestCommonDirectory(IReadOnlyList<string> directories)
    {
        var common = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directories[0]));

        foreach (var directory in directories.Skip(1))
        {
            var candidate = Path.GetFullPath(directory);
            while (!IsSameOrChildPath(common, candidate))
            {
                var parent = Directory.GetParent(common);
                if (parent is null)
                {
                    return null;
                }

                common = parent.FullName;
            }
        }

        return common;
    }

    private static bool IsSameOrChildPath(string parent, string candidate)
    {
        var relative = Path.GetRelativePath(parent, candidate);
        return relative.Equals(".", StringComparison.Ordinal) ||
            (!Path.IsPathRooted(relative) &&
             !relative.Equals("..", StringComparison.Ordinal) &&
             !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
    }

    private static IEnumerable<string> EnumerateFiles(string root, bool includeOtherFiles, string outputRoot)
    {
        var pending = new Stack<string>();
        pending.Push(root);

        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            IEnumerable<string> files;
            IEnumerable<string> directories;

            try
            {
                files = Directory.EnumerateFiles(directory).ToArray();
                directories = Directory.EnumerateDirectories(directory).ToArray();
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }
            catch (IOException)
            {
                continue;
            }

            foreach (var file in files)
            {
                if (includeOtherFiles || SupportedExtensions.Contains(Path.GetExtension(file)))
                {
                    yield return file;
                }
            }

            foreach (var child in directories)
            {
                var info = new DirectoryInfo(child);
                if (!info.Name.Equals(".min", StringComparison.OrdinalIgnoreCase) &&
                    !Path.GetFullPath(child).Equals(Path.GetFullPath(outputRoot), StringComparison.OrdinalIgnoreCase) &&
                    !info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    pending.Push(child);
                }
            }
        }
    }
}
