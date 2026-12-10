using System.Text.RegularExpressions;

Regex[] paths = [
    new(@"events/.*(\.sc)$"),
    new(@"gfx/.*(\.bmp|\.tga)$"),
    new(@"maps/.*(\.bsp|\.txt)$"),
    new(@"models/.*(\.mdl)$"),
    new(@"overviews/.*(\.bmp|\.tga|\.txt)$"),
    new(@"sound/.*(\.wav)$"),
    new(@"sprites/.*(\.spr|\.tga|\.txt)$"),
    new(@".*(\.wad)$"),
];

Dictionary<string, string> BuildCaseMap(string baseDir)
{
    var lowerCaseToFileName = new Dictionary<string, string>();
    foreach (var fileName in Directory.GetFiles(baseDir, "*.*", new EnumerationOptions()
    {
        RecurseSubdirectories = true
    }))
    {
        var mixedCaseFileName = Path.GetRelativePath(baseDir, Path.GetFullPath(fileName)).Replace('\\', '/');
        var lowerCaseFileName = mixedCaseFileName.ToLowerInvariant();
        if (mixedCaseFileName == lowerCaseFileName)
            continue;

        if (!paths.Any(p => p.IsMatch(lowerCaseFileName)))
            continue;

        lowerCaseToFileName.Add(lowerCaseFileName, mixedCaseFileName);
    }
    return lowerCaseToFileName;
}

string[] ListGameDirs(string baseDir) => Directory.GetDirectories(baseDir)
    .Select(d => Path.GetFileName(d))
    .Where(d => !d.StartsWith('.'))
    .OrderBy(d => d.Equals("crossplay", StringComparison.OrdinalIgnoreCase) ? 0 : d.Equals("valve", StringComparison.OrdinalIgnoreCase) ? 1 : 2)
    .ThenBy(d => d, StringComparer.OrdinalIgnoreCase)
    .ToArray();

IResult Serve(string baseDir, Dictionary<string, string> lowerCaseToFileName, string[] gameDirs, string? fileName)
{
    if (string.IsNullOrEmpty(fileName) || fileName.Contains("..") || fileName.StartsWith(".") || fileName.StartsWith('/') || fileName.Contains(":") || fileName.Contains('\\'))
        return Results.NotFound();

    var lowerCaseFileName = fileName.ToLowerInvariant();

    if (!paths.Any(p => p.IsMatch(lowerCaseFileName)))
        return Results.NotFound();

    string? Resolve(string gameDir, string file)
    {
        var relativePath = Path.GetRelativePath(baseDir, Path.GetFullPath(Path.Combine(baseDir, gameDir, file))).Replace('\\', '/');
        if (lowerCaseToFileName.TryGetValue(relativePath, out string? mixedCasePath))
            relativePath = mixedCasePath;

        var fullPath = Path.GetFullPath(Path.Combine(baseDir, relativePath));
        return File.Exists(fullPath) ? fullPath : null;
    }

    foreach (var gameDir in gameDirs)
    {
        if (Resolve(gameDir, lowerCaseFileName) is { } fullPath)
            return Results.File(fullPath);
    }

    var parts = lowerCaseFileName.Split('/', 3);
    var virtualGameDir = parts.Length == 3 ? gameDirs.FirstOrDefault(g => g.Equals(parts[1], StringComparison.OrdinalIgnoreCase)) : null;
    if (virtualGameDir != null && Resolve(virtualGameDir, $"{parts[0]}/{parts[2]}") is { } virtualPath)
        return Results.File(virtualPath);

    return Results.NotFound();
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddResponseCompression();

var instances = builder.Configuration.GetSection("Instances").GetChildren()
    .Where(c => !string.IsNullOrEmpty(c.Value))
    .ToDictionary(c => c.Key, c => (Root: c.Value!, Map: BuildCaseMap(c.Value!), Dirs: ListGameDirs(c.Value!)), StringComparer.OrdinalIgnoreCase);

var app = builder.Build();

app.UseResponseCompression();

if (instances.Count == 0)
{
    var map = BuildCaseMap("..");
    var dirs = ListGameDirs("..");
    app.MapGet("/{**fileName}", (string? fileName) => Serve("..", map, dirs, fileName));
}
else
{
    app.MapGet("/{instance}/{**fileName}", (string instance, string? fileName) =>
        instances.TryGetValue(instance, out var i) ? Serve(i.Root, i.Map, i.Dirs, fileName) : Results.NotFound());
}

app.Run();
