using System.Text;
using NUglify;
using NUglify.Css;
using NUglify.Html;
using NUglify.JavaScript;

namespace MinifyApp;

internal sealed record PlannedJob(string Label, string Input, string? Output, string? Error = null);

internal sealed record JobResult(bool Ok, long Before = 0, long After = 0, string? Output = null, string? Error = null);

internal static class MinifyEngine
{
    private static readonly HashSet<string> SupportedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".html", ".css", ".js" };

    public static IReadOnlyList<PlannedJob> Plan(IReadOnlyList<string> targets, string? destination)
    {
        var jobs = new List<PlannedJob>();
        var useNamespace = targets.Count > 1;

        foreach (var targetValue in targets)
        {
            var target = Path.GetFullPath(targetValue);

            if (Directory.Exists(target))
            {
                PlanDirectory(target, destination, useNamespace, jobs);
            }
            else if (File.Exists(target))
            {
                PlanFile(target, destination, jobs);
            }
            else
            {
                jobs.Add(new PlannedJob(Path.GetFileName(target), target, null, "Not found on disk"));
            }
        }

        return jobs;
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

            var source = await File.ReadAllTextAsync(job.Input, Encoding.UTF8);
            var result = Minify(job.Input, source, settings);

            if (result.HasErrors)
            {
                throw new InvalidDataException(string.Join("; ", result.Errors.Select(error => error.ToString())));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            await File.WriteAllTextAsync(output, result.Code, new UTF8Encoding(false));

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
        ICollection<PlannedJob> jobs)
    {
        var files = EnumerateSourceFiles(root).OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        var outputRoot = destination is null
            ? Path.Combine(root, ".min")
            : useNamespace
                ? Path.Combine(destination, new DirectoryInfo(root).Name)
                : destination;

        if (files.Length == 0)
        {
            jobs.Add(new PlannedJob(new DirectoryInfo(root).Name, root, null, "No HTML, CSS or JS files inside"));
            return;
        }

        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(root, file);
            jobs.Add(new PlannedJob(
                Path.Combine(new DirectoryInfo(root).Name, relative),
                file,
                Path.Combine(outputRoot, relative)));
        }
    }

    private static void PlanFile(string target, string? destination, ICollection<PlannedJob> jobs)
    {
        var extension = Path.GetExtension(target);
        if (!SupportedExtensions.Contains(extension))
        {
            jobs.Add(new PlannedJob(
                Path.GetFileName(target),
                target,
                null,
                $"{(extension.Length == 0 ? "No extension" : extension)} is not supported"));
            return;
        }

        var output = Path.Combine(
            destination ?? Path.Combine(Path.GetDirectoryName(target)!, ".min"),
            Path.GetFileName(target));

        jobs.Add(new PlannedJob(Path.GetFileName(target), target, output));
    }

    private static IEnumerable<string> EnumerateSourceFiles(string root)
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
                if (SupportedExtensions.Contains(Path.GetExtension(file)))
                {
                    yield return file;
                }
            }

            foreach (var child in directories)
            {
                var info = new DirectoryInfo(child);
                if (!info.Name.Equals(".min", StringComparison.OrdinalIgnoreCase) &&
                    !info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    pending.Push(child);
                }
            }
        }
    }
}
