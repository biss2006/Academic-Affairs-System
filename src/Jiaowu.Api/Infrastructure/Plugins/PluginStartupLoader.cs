using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Jiaowu.Plugin.Abstractions;
using Microsoft.AspNetCore.Mvc.ApplicationParts;

namespace Jiaowu.Api.Infrastructure.Plugins;

public sealed record LoadedPluginState(
    Guid ReleaseId,
    string PluginId,
    string Version,
    bool Loaded,
    string? Error);

public sealed class PluginStartupState(IReadOnlyList<LoadedPluginState> plugins)
{
    public IReadOnlyList<LoadedPluginState> Plugins { get; } = plugins;
}

public sealed class PluginStartupLoadResult(
    IReadOnlyList<Assembly> assemblies,
    PluginStartupState state)
{
    public IReadOnlyList<Assembly> Assemblies { get; } = assemblies;
    public PluginStartupState State { get; } = state;

    public void AddApplicationParts(IMvcBuilder mvc)
    {
        foreach (var assembly in Assemblies)
            mvc.PartManager.ApplicationParts.Add(new AssemblyPart(assembly));
    }
}

public static class PluginStartupLoader
{
    public static PluginStartupLoadResult LoadAndConfigure(
        IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment,
        PluginPlatformOptions options)
    {
        var root = Path.GetFullPath(options.StoragePath, environment.ContentRootPath);
        var activeDirectory = Path.Combine(root, "active");
        if (!Directory.Exists(activeDirectory))
            return new PluginStartupLoadResult([], new PluginStartupState([]));

        var validator = new PluginPackageValidator(options, environment);
        var assemblies = new List<Assembly>();
        var states = new List<LoadedPluginState>();
        foreach (var pointerPath in Directory.EnumerateFiles(activeDirectory, "*.json"))
        {
            PluginActivationPointer? pointer = null;
            try
            {
                pointer = JsonSerializer.Deserialize<PluginActivationPointer>(
                    File.ReadAllText(pointerPath));
                if (pointer is null)
                    throw new PluginPackageException("激活指针为空。");

                var packagePath = ResolveInsideRoot(root, pointer.PackagePath);
                var package = File.ReadAllBytes(packagePath);
                var signature = Convert.FromBase64String(pointer.SignatureBase64);
                var validated = validator.Validate(package, signature);
                if (!string.Equals(validated.Manifest.Id, pointer.PluginId,
                        StringComparison.Ordinal) ||
                    !string.Equals(validated.Manifest.Version, pointer.Version,
                        StringComparison.Ordinal) ||
                    !string.Equals(validated.Sha256, pointer.Sha256,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new PluginPackageException("激活指针与插件包清单不一致。");
                }

                var expanded = ExpandPackage(root, validated, package);
                var assemblyPath = ResolveInsideRoot(
                    expanded,
                    validated.Manifest.BackendAssembly);
                var loadContext = new PluginLoadContext(assemblyPath);
                using var assemblyStream = new MemoryStream(
                    File.ReadAllBytes(assemblyPath),
                    writable: false);
                var assembly = loadContext.LoadFromStream(assemblyStream);
                var moduleType = assembly.GetType(
                    validated.Manifest.ModuleType,
                    throwOnError: true,
                    ignoreCase: false);
                if (moduleType is null || moduleType.IsAbstract ||
                    !typeof(IJiaowuPluginModule).IsAssignableFrom(moduleType))
                {
                    throw new PluginPackageException(
                        "ModuleType 必须实现 IJiaowuPluginModule。");
                }

                var module = (IJiaowuPluginModule?)Activator.CreateInstance(moduleType)
                    ?? throw new PluginPackageException("无法创建插件模块实例。");
                module.ConfigureServices(services, configuration);
                RegisterDeclaredServices(services, assembly);
                assemblies.Add(assembly);
                states.Add(new LoadedPluginState(
                    pointer.ReleaseId,
                    pointer.PluginId,
                    pointer.Version,
                    true,
                    null));
            }
            catch (Exception exception)
            {
                states.Add(new LoadedPluginState(
                    pointer?.ReleaseId ?? Guid.Empty,
                    pointer?.PluginId ?? Path.GetFileNameWithoutExtension(pointerPath),
                    pointer?.Version ?? "unknown",
                    false,
                    exception.Message));
            }
        }

        return new PluginStartupLoadResult(assemblies, new PluginStartupState(states));
    }

    private static void RegisterDeclaredServices(
        IServiceCollection services,
        Assembly assembly)
    {
        foreach (var type in assembly.GetTypes().Where(x =>
                     x is { IsAbstract: false, IsClass: true }))
        {
            if (typeof(IPluginDatabaseMigration).IsAssignableFrom(type))
                services.AddSingleton(typeof(IPluginDatabaseMigration), type);
            if (typeof(IPluginBackgroundTask).IsAssignableFrom(type))
                services.AddSingleton(typeof(IPluginBackgroundTask), type);
        }
    }

    private static string ExpandPackage(
        string root,
        ValidatedPluginPackage validated,
        byte[] package)
    {
        var target = Path.Combine(
            root,
            "expanded",
            validated.Manifest.Id,
            validated.Manifest.Version,
            validated.Sha256);
        if (Directory.Exists(target)) return target;

        var temporary = $"{target}.{Guid.NewGuid():N}.tmp";
        Directory.CreateDirectory(temporary);
        try
        {
            using var stream = new MemoryStream(package, writable: false);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            foreach (var entry in archive.Entries)
            {
                var normalized = PluginPackageValidator.NormalizeEntryPath(entry.FullName);
                var destination = ResolveInsideRoot(temporary, normalized);
                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                {
                    Directory.CreateDirectory(destination);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, overwrite: false);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Directory.Move(temporary, target);
        }
        catch
        {
            if (Directory.Exists(temporary)) Directory.Delete(temporary, recursive: true);
            throw;
        }
        return target;
    }

    private static string ResolveInsideRoot(string root, string relativePath)
    {
        var normalizedRoot = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var target = Path.GetFullPath(relativePath, normalizedRoot);
        if (!target.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            throw new PluginPackageException("插件文件路径超出受控存储目录。");
        return target;
    }

    private sealed class PluginLoadContext(string mainAssemblyPath)
        : AssemblyLoadContext(isCollectible: false)
    {
        private readonly AssemblyDependencyResolver resolver =
            new(mainAssemblyPath);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name == typeof(IJiaowuPluginModule).Assembly.GetName().Name)
                return null;
            var path = resolver.ResolveAssemblyToPath(assemblyName);
            return path is null ? null : LoadFromAssemblyPath(path);
        }

        protected override nint LoadUnmanagedDll(string unmanagedDllName)
        {
            var path = resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            return path is null ? nint.Zero : LoadUnmanagedDllFromPath(path);
        }
    }
}
