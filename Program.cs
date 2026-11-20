using System.Text.RegularExpressions;

Regex[] paths = [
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

IResult Serve(string baseDir, Dictionary<string, string> lowerCaseToFileName, string gameDirString, string fileName)
{
    if (gameDirString.Contains('.') || gameDirString.Contains('/') || gameDirString.Contains('\\') || fileName.Contains("..") || fileName.StartsWith(".") || fileName.Contains(":") || fileName.Contains('\\'))
        return Results.NotFound();

    var lowerCaseFileName = fileName.ToLowerInvariant();

    if (!paths.Any(p => p.IsMatch(lowerCaseFileName)))
        return Results.NotFound();

    var gameDirs = gameDirString.Split('+', StringSplitOptions.RemoveEmptyEntries);
    foreach (var gameDir in gameDirs)
    {
        var relativePath = Path.GetRelativePath(baseDir, Path.GetFullPath(Path.Combine(baseDir, gameDir, lowerCaseFileName))).Replace('\\', '/');
        if (lowerCaseToFileName.TryGetValue(relativePath, out string? mixedCasePath))
            relativePath = mixedCasePath;

        var fullPath = Path.GetFullPath(Path.Combine(baseDir, relativePath));

        if (!File.Exists(fullPath))
            continue;

        return Results.File(fullPath);
    }
    return Results.NotFound();
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddResponseCompression();

var instances = builder.Configuration.GetSection("Instances").GetChildren()
    .Where(c => !string.IsNullOrEmpty(c.Value))
    .ToDictionary(c => c.Key, c => (Root: c.Value!, Map: BuildCaseMap(c.Value!)), StringComparer.OrdinalIgnoreCase);

var app = builder.Build();

app.UseResponseCompression();

if (instances.Count == 0)
{
    var map = BuildCaseMap("..");
    app.MapGet("/{gameDirString}/{**fileName}", (string gameDirString, string fileName) => Serve("..", map, gameDirString, fileName));
}
else
{
    app.MapGet("/{instance}/{gameDirString}/{**fileName}", (string instance, string gameDirString, string fileName) =>
        instances.TryGetValue(instance, out var i) ? Serve(i.Root, i.Map, gameDirString, fileName) : Results.NotFound());
}

app.Run();
