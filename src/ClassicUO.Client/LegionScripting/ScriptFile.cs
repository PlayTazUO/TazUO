using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ClassicUO.Game;
using ClassicUO.Utility.Logging;
using IronPython.Hosting;
using Microsoft.Scripting.Hosting;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;

namespace ClassicUO.LegionScripting;

public partial class ScriptFile : IDisposable
{
    /// <summary>Directory the script lives in. For a zip entry, the scripts root rather than the archive.</summary>
    public string Path;

    /// <summary>File name with extension; also what the UI labels the script with.</summary>
    public string FileName;

    /// <summary>Full path, or <c>&lt;zip&gt;::&lt;entry&gt;</c> for a script inside an archive.</summary>
    public string FullPath;

    /// <summary>First path segment below the scripts root, used to group scripts in the UI.</summary>
    public string Group = string.Empty;

    /// <summary>Second path segment below the scripts root; empty when the script is not that deep.</summary>
    public string SubGroup = string.Empty;

    /// <summary>
    /// The file's lines, verbatim and without line endings. This is the editable form: anything that
    /// rewrites the script works on these and writes them back through
    /// <see cref="OverrideFileContents" />.
    /// </summary>
    public string[] FileContents;

    /// <summary>
    /// The source the executors actually run. Not a plain join of <see cref="FileContents" /> - the
    /// script's <c>API</c> imports are blanked out, keeping their newlines so line numbers still
    /// agree with the lines array. Rebuilt by <see cref="ReadFromFile" />, which is the only thing
    /// that should assign it.
    /// </summary>
    public string FileContentsJoined;

    /// <summary>Thread the script runs on; null once it has been stopped and cleaned up.</summary>
    public Thread ScriptThread;

    /// <summary>
    /// This script's own IronPython engine, created on play. Kept between runs unless module caching
    /// is disabled, in which case it is dropped on stop so the next run recompiles.
    /// </summary>
    public ScriptEngine PythonEngine;

    /// <summary>Scope the Python module executes in; recreated per run and cleared on stop.</summary>
    public ScriptScope PythonScope;

    /// <summary>
    /// The <c>API</c> instance this run is bound to. Disposed when the script stops, after which its
    /// calls no-op - a detached run holding a stale reference cannot act on the world.
    /// </summary>
    public LegionAPI ScopedApi;

    /// <summary>Which language the script is in, decided by the file extension.</summary>
    public ScriptType Type;

    /// <summary>
    /// Cached Roslyn compilation of the wrapped source. Nulled when the file's contents change or
    /// module caching is off, which is what forces a recompile.
    /// </summary>
    public Script<object> CSharpCompiledScript;

    /// <summary>
    /// One-based line in the generated wrapper at which the user's own code begins, so a compiler
    /// diagnostic or stack frame can be mapped back to a line of the user's file.
    /// </summary>
    public int UserCodeStartLine { get; private set; }

    public bool IsPlaying => ScriptThread != null;

    /// <summary>
    /// A thread (Python) or run task (C#) that kept executing after the script was detached because
    /// it could not be interrupted (e.g. a pure CPU loop that never blocks). It is inert - the API is
    /// disposed and its main-thread calls no-op on the canceled token - and dies with the process.
    /// While alive it blocks the script from being restarted.
    /// </summary>
    public Thread ZombieThread;
    public Task<ScriptState<object>> CSharpRunTask;

    public bool IsZombie => ZombieThread is { IsAlive: true } || CSharpRunTask is { IsCompleted: false };

    /// <summary>
    /// Stable, portable identifier: the script's path relative to the LegionScripts root,
    /// normalized to '/'. Unique across groups/subgroups and zip entries
    /// (zip form: "<relative-zip>::<entry>"). Used to bind scripts to UI without colliding
    /// on bare file names.
    /// </summary>
    public string RelativePath => ToRelativeId(LegionScripting.ScriptPath, FullPath);

    /// <summary>Computes <see cref="RelativePath"/> from a scripts root and a full path. Pure.</summary>
    public static string ToRelativeId(string scriptRoot, string fullPath)
    {
        if (string.IsNullOrEmpty(fullPath))
            return string.Empty;

        string full = fullPath.Replace('\\', '/');
        string root = (scriptRoot ?? string.Empty).Replace('\\', '/').TrimEnd('/');

        // Strip the root only on a path-segment boundary, so a sibling dir that merely shares
        // the root as a string prefix (e.g. ".../LegionScripts2/...") is not stripped.
        if (root.Length > 0)
        {
            if (full.Equals(root, System.StringComparison.Ordinal))
                full = string.Empty;
            else if (full.StartsWith(root + "/", System.StringComparison.Ordinal))
                full = full.Substring(root.Length);
        }

        return full.TrimStart('/');
    }

    public enum ScriptType
    {
        Python,
        CSharp
    }

    protected World World;
    private bool _disposed;

    public ScriptFile(World world, string path, string fileName)
    {
        World = world;
        Path = path;

        string cleanPath = path.Replace(System.IO.Path.DirectorySeparatorChar, '/');
        string cleanBasePath = LegionScripting.ScriptPath.Replace(System.IO.Path.DirectorySeparatorChar, '/');
        int rootIndex = cleanPath.IndexOf(cleanBasePath, StringComparison.OrdinalIgnoreCase);

        // Only strip the root when it is actually part of the path, otherwise leave it alone.
        cleanPath = rootIndex >= 0 ? cleanPath.Substring(rootIndex + cleanBasePath.Length) : cleanPath;

        if (cleanPath.Length > 0)
        {
            string[] paths = cleanPath.Split(['/'], StringSplitOptions.RemoveEmptyEntries);
            if (paths.Length > 0)
                Group = paths[0];
            if (paths.Length > 1)
                SubGroup = paths[1];
        }

        FileName = fileName;
        FullPath = System.IO.Path.Combine(Path, FileName);
        FileContents = ReadFromFile();

        // Determine script type based on extension
        if (fileName.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            Type = ScriptType.CSharp;
        else
            Type = ScriptType.Python;
    }

    /// <summary>Replaces the script's contents on disk and re-reads them</summary>
    /// <param name="contents">New contents, newline-joined</param>
    /// <returns>Whether the write landed; a failure is logged to the game window and nothing changes</returns>
    public virtual bool OverrideFileContents(string contents)
    {
        string temp = System.IO.Path.GetTempFileName();

        try
        {
            File.WriteAllText(temp, contents);
            File.Move(temp, FullPath, true);

            // Re-read so the object does not keep serving the contents it had before the write.
            // Anything holding this ScriptFile - editors, the constants window - would otherwise
            // stay stale until something else happened to call ReadFromFile.
            FileContents = ReadFromFile();

            GameActions.Print(World, $"Saved {FileName}.");

            return true;
        }
        catch (Exception ex)
        {
            GameActions.Print(World, ex.ToString());

            return false;
        }
    }

    public virtual string[] ReadFromFile()
    {
        try
        {
            string[] c = File.ReadAllLines(FullPath, Encoding.UTF8);
            string newContents = string.Join("\n", c);

            // Check if contents changed for C# scripts and invalidate cache
            if (Type == ScriptType.CSharp && FileContentsJoined != newContents)
            {
                CSharpCompiledScript = null;
            }

            FileContentsJoined = newContents;

            string pattern = @"^\s*(?:from\s+[\w.]+\s+import\s+API|import\s+API)\s*$";
            FileContentsJoined = System.Text.RegularExpressions.Regex.Replace(FileContentsJoined, pattern, string.Empty, System.Text.RegularExpressions.RegexOptions.Multiline);

            return c;
        }
        catch (Exception e)
        {
            Log.Error($"Error reading script file: {e}");
            return [];
        }
    }

    public virtual bool FileExists() => File.Exists(FullPath);

    public virtual void SetupPythonEngine()
    {
        if (PythonEngine != null && !LegionScripting.LScriptSettings.DisableModuleCache)
            return;

        PythonEngine = Python.CreateEngine(new Dictionary<string, object>() { { "RecursionLimit", 100 } });

        string dir = System.IO.Path.GetDirectoryName(FullPath);
        ICollection<string> paths = PythonEngine.GetSearchPaths();
        paths.Add(System.IO.Path.Combine(CUOEnviroment.ExecutablePath, "iplib"));
        paths.Add(System.IO.Path.Combine(CUOEnviroment.ExecutablePath, "LegionScripts"));

        paths.Add(!string.IsNullOrWhiteSpace(dir) ? dir : Environment.CurrentDirectory);

        PythonEngine.SetSearchPaths(paths);
    }

    public void SetupPythonScope()
    {
        PythonScope = PythonEngine.CreateScope();
        var api = new LegionAPI(new PythonCallbackChannel(PythonEngine), this);
        ScopedApi = api;
        PythonEngine.GetBuiltinModule().SetVariable("API", api);
    }

    public void PythonScriptStopped()
    {
        ScopedApi?.CloseGumps();
        ScopedApi?.Dispose();

        PythonScope = null;
        ScopedApi = null;
        if (LegionScripting.LScriptSettings.DisableModuleCache)
            PythonEngine = null;
    }

    private static (string[], string) ExciseUsingDirectives(string code)
    {
        Regex usingDirectiveRx = MatchUsingDirectives();
        MatchCollection matches = usingDirectiveRx.Matches(code);

        if (matches.Count == 0)
            return ([], code);

        var usings = new List<string>();

        // Process matches in reverse order to keep indices valid
        for (int i = matches.Count - 1; i >= 0; i--)
        {
            Match match = matches[i];
            usings.Add(match.Value);
            code = code.Remove(match.Index, match.Length);
        }

        // Reverse the list since we collected in reverse order
        usings.Reverse();

        return (usings.ToArray(), code.Trim());
    }

    private static (string code, int userCodeStartLine1Based) GenerateUserCodeWrapper(string userCode)
    {
        var (usingDirectives, userCodeWithoutUsings) = ExciseUsingDirectives(userCode);

        string proxyClassName = $"LegionAPIProxy{Guid.NewGuid().ToString().Replace("-", "")}";
        string proxyCode = $$"""
                             global using static {{proxyClassName}};

                             {{string.Join('\n', usingDirectives)}}

                             public static class {{proxyClassName}}
                             {
                                 public static LegionAPI API { get; set; }
                             }

                             {{proxyClassName}}.API = GlobalApiInstance;

                             """;
        int proxyCodeLineCount = proxyCode.Split(["\n", "\r", "\r\n"], StringSplitOptions.None).Length;

        // The user code starts after the proxy code MINUS the number of using directives (as they were originally provided by the user)
        int userCodeStartLine1Based = proxyCodeLineCount - usingDirectives.Length;
        string finalCode = proxyCode + userCodeWithoutUsings;

        return (finalCode, userCodeStartLine1Based);
    }


    public void SetupCSharpScript()
    {
        // Reuse cached compilation if available
        if (CSharpCompiledScript != null && !LegionScripting.LScriptSettings.DisableModuleCache)
            return;

        // Configure script options with assemblies and imports
        ScriptOptions options = ScriptOptions.Default
            .WithReferences(
                typeof(object).Assembly,                             // System
                typeof(Enumerable).Assembly,                         // System.Linq
                typeof(List<>).Assembly,                             // System.Collections.Generic
                typeof(LegionAPI).Assembly,                          // ClassicUO.LegionScripting
                typeof(Microsoft.Xna.Framework.Vector3).Assembly     // Microsoft.Xna.Framework
            )
            .WithImports(
                "System",
                "System.Linq",
                "System.Collections.Generic",
                "System.Threading.Tasks",
                "ClassicUO.LegionScripting",
                "ClassicUO.LegionScripting.ApiClasses"
            )
            .WithEmitDebugInformation(true)
            .WithFileEncoding(Encoding.UTF8)
            .WithFilePath(FullPath);

        // Compile the script
        (string code, int userCodeStartLine) = GenerateUserCodeWrapper(FileContentsJoined);
        CSharpCompiledScript = CSharpScript.Create<object>(code, options, typeof(ScriptGlobals));
        UserCodeStartLine = userCodeStartLine;

        // Pre-compile to catch compilation errors early
        CSharpCompiledScript.Compile();
    }

    public void SetupCSharpGlobals()
    {
        var api = new LegionAPI(new CSharpCallbackChannel(), this);
        ScopedApi = api;
    }

    public void CSharpScriptStopped()
    {
        ScopedApi?.CloseGumps();
        ScopedApi?.Dispose();
        ScopedApi = null;

        // If the run task is still executing (a busy loop the cancellation token can't stop), keep
        // the reference so the script is recognized as a zombie; otherwise drop it.
        if (CSharpRunTask is { IsCompleted: true })
            CSharpRunTask = null;

        // Clear compilation cache if module caching disabled
        if (LegionScripting.LScriptSettings.DisableModuleCache)
            CSharpCompiledScript = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        if (Type == ScriptType.Python)
            PythonScriptStopped();
        else
            CSharpScriptStopped();

        GC.SuppressFinalize(this);
        _disposed = true;
    }

    [GeneratedRegex(@"^using\s+\w[\w\d]*(?:\.\w[\w\d]*)*;$", RegexOptions.Multiline | RegexOptions.Compiled)]
    private static partial Regex MatchUsingDirectives();
}
