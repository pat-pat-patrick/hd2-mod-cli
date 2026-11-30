using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace Hd2Mod
{
    /// <summary>A plugin's own command in a process of its own (0.27.0): host["run_command"]
    /// starts this program again, as "--plugin-command FILE COMMAND ARGS...", and that process
    /// runs the added plugin FILE's Run(command, args, output, host) and ends. For what must not
    /// run in the manager's process: Lobby Browser's scan initialises Steamworks as Helldivers 2,
    /// and Steam's Stop ends the process that did, which must not be the manager (the user,
    /// 2026-11-30). A community plugin carries no program of its own (README, Requirements 5):
    /// the process is this program, and its code is the plugin's, built from its source.
    ///
    /// The window and the command line both answer it, before anything else they do: no window,
    /// no single-instance hand-over, nothing a start does. Only an added plugin, by its file name
    /// in the plugins folder, is run, never a path: this program never loads a DLL it was handed.</summary>
    public static partial class PluginFiles
    {
        public const string CommandFlag = "--plugin-command";

        /// <summary>The program run_command starts; tests set it (their own process is the test host).</summary>
        public static string ProcessExe;

        /// <summary>Whether this start is a plugin's command (CommandFlag first).</summary>
        public static bool IsCommandStart(string[] args) => args.Length > 0 && args[0] == CommandFlag;

        /// <summary>A plugin's command in a process of its own: this program, started without a
        /// window, its standard input, output and error redirected and read as UTF-8. input is
        /// written to its standard input, which is then closed (null: closed at once). The plugin
        /// reads the output (a line at a time while it runs, or to the end), waits for the
        /// process and disposes of it; its exit code is what Run returned (1 when Run threw, 2
        /// for a wrong command line here). The new process has the same settings folder and
        /// language as this one.</summary>
        public static Process RunCommand(string file, string command, string[] args, string input)
        {
            if (!IsAdded(file)) throw new ModError("no plugin " + file + " has been added (plugins lists them)", "plugin_missing", file);
            if (string.IsNullOrEmpty(command)) throw new ModError("run_command needs a command", "plugin_failed", file);
            var exe = ProcessExe ?? Process.GetCurrentProcess().MainModule.FileName;
            var argv = new[] { CommandFlag, file, command }.Concat(args ?? new string[0]);
            var utf8 = new UTF8Encoding(false);
            var psi = new ProcessStartInfo(exe, string.Join(" ", argv.Select(Quote)))
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = utf8, StandardErrorEncoding = utf8,
                WorkingDirectory = Path.GetDirectoryName(exe),
            };
            psi.EnvironmentVariables["HD2MOD_HOME"] = Store.Home;
            psi.EnvironmentVariables[LangVariable] = PluginHost.Lang();
            ManagerLog.Info("run_command: " + file + " " + command + " (a process of its own)");
            var p = Process.Start(psi);
            // the bytes, not StandardInput's writer: that one encodes in the console's code page,
            // which a window has none of
            var stdin = p.StandardInput.BaseStream;
            try
            {
                if (!string.IsNullOrEmpty(input))
                {
                    var bytes = utf8.GetBytes(input);
                    stdin.Write(bytes, 0, bytes.Length);
                }
            }
            catch (IOException) { }                 // it ended before reading: its exit code says why
            finally { try { stdin.Close(); } catch (IOException) { } }
            return p;
        }

        /// <summary>The language the starting process shows, for the new one's host["lang"].</summary>
        const string LangVariable = "HD2QD_PLUGIN_LANG";

        /// <summary>A file name of an added plugin: the plugins folder's own HD2QD.*.dll, never a path.</summary>
        static bool IsAdded(string file) =>
            file != null && Name.IsMatch(file) && Path.GetFileName(file) == file && File.Exists(PathOf(file));

        /// <summary>This process is a plugin's command (args: CommandFlag FILE COMMAND ARGS...):
        /// runs it with the standard streams as UTF-8 and returns the exit code.</summary>
        public static int ServeCommand(string[] args) =>
            ServeCommand(args, new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)),
                         new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true },
                         new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });

        /// <summary>The same on given streams (tests). Console's own streams become these too, for
        /// a plugin that reads Console.In or writes Console.Out.</summary>
        public static int ServeCommand(string[] args, TextReader input, TextWriter output, TextWriter err)
        {
            ManagerLog.Where = "plugin command";
            Console.SetIn(input);
            Console.SetOut(output);
            Console.SetError(err);
            if (Environment.GetEnvironmentVariable(LangVariable) is string lang && lang.Length > 0) PluginHost.Lang = () => lang;
            if (args.Length < 3 || args[0] != CommandFlag)
            {
                err.WriteLine("usage: " + CommandFlag + " HD2QD.<name>.dll COMMAND [ARGS...]");
                return 2;
            }
            var file = args[1];
            var command = args[2];
            if (!IsAdded(file))
            {
                err.WriteLine("no plugin " + file + " has been added (plugins lists them)");
                return 2;
            }
            var t = Load(PathOf(file), null, Api, out var why);
            if (t == null)
            {
                err.WriteLine(file + " cannot be used: " + (why == "api" ? "for another version of this program" : "damaged"));
                return 2;
            }
            if (t.GetMethod("Run") == null)
            {
                err.WriteLine(file + " has no Run(command, args, output, host)");
                return 2;
            }
            ManagerLog.Info("plugin command: " + file + " " + command);
            try
            {
                var r = Call(t, "Run", command, args.Skip(3).ToArray(), output, PluginHost.Make());
                output.Flush();
                return r is int n ? n : 0;
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                err.WriteLine(file + ": " + command + ": " + e.Message);
                ManagerLog.Warn("plugin command refused: " + file + " " + command + ": " + e.Message);
                return 1;
            }
        }

        /// <summary>One argument as CommandLineToArgvW reads it back.</summary>
        static string Quote(string a)
        {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
            var s = new StringBuilder("\"");
            int slashes = 0;
            foreach (var c in a)
            {
                if (c == '\\') { slashes++; continue; }
                s.Append('\\', c == '"' ? slashes * 2 + 1 : slashes);
                slashes = 0;
                s.Append(c);
            }
            s.Append('\\', slashes * 2).Append('"');
            return s.ToString();
        }
    }
}
