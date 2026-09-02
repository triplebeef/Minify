using MinifyApp;

var testRoot = Path.Combine(Path.GetTempPath(), $"minify-smoke-{Guid.NewGuid():N}");

try
{
    Directory.CreateDirectory(Path.Combine(testRoot, "assets"));
    Directory.CreateDirectory(Path.Combine(testRoot, ".min"));

    await File.WriteAllTextAsync(
        Path.Combine(testRoot, "index.html"),
        "<!doctype html>\n<html>  <body>  <p>Hello world</p>  </body> </html>");
    await File.WriteAllTextAsync(
        Path.Combine(testRoot, "assets", "site.css"),
        "/* remove */\nbody { color: #ffffff; margin: 0px 0px 0px 0px; }");
    await File.WriteAllTextAsync(
        Path.Combine(testRoot, "assets", "site.js"),
        "// remove\nfunction add(first, second) { return first + second; } console.log(add(1, 2));");
    await File.WriteAllTextAsync(Path.Combine(testRoot, ".min", "ignored.js"), "var ignored = true;");

    var jobs = MinifyEngine.Plan([testRoot], null);
    Assert(jobs.Count == 3, $"Expected 3 planned files, got {jobs.Count}");
    Assert(jobs.All(job => !job.Input.Contains($"{Path.DirectorySeparatorChar}.min{Path.DirectorySeparatorChar}")), ".min folder was not ignored");

    foreach (var job in jobs)
    {
        var result = await MinifyEngine.RunAsync(job, new AppSettings());
        Assert(result.Ok, result.Error ?? $"Could not minify {job.Input}");
        Assert(result.Output is not null && File.Exists(result.Output), "Output was not created");
        Assert(result.After < result.Before, $"Output was not smaller for {job.Input}");
    }

    var unsupported = Path.Combine(testRoot, "notes.txt");
    await File.WriteAllTextAsync(unsupported, "not supported");
    var unsupportedJob = MinifyEngine.Plan([unsupported], null).Single();
    Assert(unsupportedJob.Error?.Contains("not supported", StringComparison.OrdinalIgnoreCase) == true, "Unsupported input was accepted");

    var functionNames = Path.Combine(testRoot, "function-names.js");
    await File.WriteAllTextAsync(
        functionNames,
        "const handler = function descriptiveName(value) { return value + 1; }; console.log(handler(1));");
    var functionJob = MinifyEngine.Plan([functionNames], null).Single();
    var functionResult = await MinifyEngine.RunAsync(
        functionJob,
        new AppSettings(MangleNames: false, MangleFunctionNames: true));
    Assert(functionResult.Ok, functionResult.Error ?? "Independent function-name mangling failed");
    var functionOutput = await File.ReadAllTextAsync(functionResult.Output!);
    Assert(!functionOutput.Contains("descriptiveName", StringComparison.Ordinal), "Function expression name was not removed");
    Assert(functionOutput.Contains("value", StringComparison.Ordinal), "Local name was changed while local mangling was disabled");

    Console.WriteLine("Smoke tests passed.");
}
finally
{
    if (Directory.Exists(testRoot))
    {
        Directory.Delete(testRoot, true);
    }
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
