using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Text;
using System.Web.Script.Serialization;

internal static class ResumeConnection
{
    public static async Task CheckAsync(ChatTarget target)
    {
        string cli = target.Host == "local" ? await CodexQueue.FindAsync().ConfigureAwait(false) : null;
        if (cli != null)
        {
            await CodexQueue.CheckAsync(cli, target).ConfigureAwait(false);
            return;
        }

        using (var desktop = new DesktopConnection())
            await desktop.CheckAsync(target).ConfigureAwait(false);
    }

    public static async Task<DeliveryReceipt> SendAsync(ChatTarget target)
    {
        string cli = target.Host == "local" ? await CodexQueue.FindAsync().ConfigureAwait(false) : null;
        if (cli != null)
            return await CodexQueue.SendAsync(cli, target).ConfigureAwait(false);

        using (var desktop = new DesktopConnection())
            return await desktop.SendAsync(target).ConfigureAwait(false);
    }
}

internal static class CodexQueue
{
    internal static async Task<string> FindAsync()
    {
        foreach (string candidate in ExecutablePaths())
        {
            try
            {
                var result = await RunAsync(candidate, "queue --help", 6000).ConfigureAwait(false);
                if (result.ExitCode == 0 && result.Output.Contains("--thread") && result.Output.Contains("--message") && result.Output.Contains("--resume"))
                    return candidate;
            }
            catch (Exception error)
            {
                if (!(error is System.ComponentModel.Win32Exception || error is IOException ||
                    error is UnauthorizedAccessException || error is TimeoutException))
                    throw;
            }
        }
        return null;
    }

    private static IEnumerable<string> ExecutablePaths()
    {
        var candidates = new List<string>();
        foreach (string name in new[] { "ChatGPT", "Codex" })
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                try
                {
                    string location = process.MainModule.FileName;
                    string directory = Path.GetDirectoryName(location);
                    if (string.Equals(Path.GetFileName(location), "codex.exe", StringComparison.OrdinalIgnoreCase))
                        candidates.Add(location);
                    else
                        candidates.Add(Path.Combine(directory, "resources", "codex.exe"));
                }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }
            }
        }

        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OpenAI", "Codex", "bin", "codex.exe"));

        try
        {
            string windowsApps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
            string[] packages = Directory.GetDirectories(windowsApps, "OpenAI.Codex_*");
            Array.Sort(packages, StringComparer.OrdinalIgnoreCase);
            Array.Reverse(packages);
            foreach (string package in packages)
                candidates.Add(Path.Combine(package, "app", "resources", "codex.exe"));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        foreach (string part in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            string folder = part.Trim().Trim('"');
            if (folder.Length > 0 && Path.IsPathRooted(folder))
                candidates.Add(Path.Combine(folder, "codex.exe"));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string candidate in candidates)
            if (seen.Add(candidate) && File.Exists(candidate))
                yield return candidate;
    }

    internal static async Task CheckAsync(string cli, ChatTarget target)
    {
        if (target.Host != "local")
            throw new ArgumentException("该对话不在本机，无法使用本地 Codex 队列。");

        var settings = StartInfo(cli, "app-server --listen stdio://");
        settings.RedirectStandardInput = true;
        using (var process = Process.Start(settings))
        {
            if (process == null)
                throw new IOException("无法启动 Codex 对话查询。");

            // Drain diagnostics separately so that an app-server warning cannot block the protocol.
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            try
            {
                var json = new JavaScriptSerializer();
                await RpcAsync(process, json, 1, "initialize",
                    new { clientInfo = new { name = "codex-resume-timer", version = "1.0.1" } })
                    .ConfigureAwait(false);

                await process.StandardInput.WriteLineAsync("{\"method\":\"initialized\"}").ConfigureAwait(false);
                await process.StandardInput.FlushAsync().ConfigureAwait(false);

                var result = await RpcAsync(process, json, 2, "thread/read",
                    new { threadId = target.Id, includeTurns = false }).ConfigureAwait(false);
                var thread = Child(result, "thread");
                if (thread == null || Text(thread, "id") != target.Id)
                    throw new InvalidOperationException("Codex 未返回与该链接一致的对话。请重新复制链接。");
            }
            catch (TimeoutException)
            {
                throw new InvalidOperationException("查询 Codex 对话超时。请稍后重试。");
            }
            finally
            {
                process.StandardInput.Close();
                // This is only the short-lived read-only lookup process created above.
                if (!process.WaitForExit(2000))
                    StopProcess(process);
                try { stderr.Wait(1000); } catch (AggregateException) { }
            }
        }
    }

    private static async Task<Dictionary<string, object>> RpcAsync(Process process, JavaScriptSerializer json,
        int id, string method, object parameters)
    {
        await process.StandardInput.WriteLineAsync(json.Serialize(new { id, method, @params = parameters }))
            .ConfigureAwait(false);
        await process.StandardInput.FlushAsync().ConfigureAwait(false);
        var timeout = Task.Delay(10000);

        while (true)
        {
            var read = process.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(read, timeout).ConfigureAwait(false) != read)
                throw new TimeoutException();
            string line = await read.ConfigureAwait(false);
            if (line == null)
                throw new IOException("Codex 对话查询进程已关闭。");

            var packet = json.Deserialize<Dictionary<string, object>>(line);
            object responseId;
            if (!packet.TryGetValue("id", out responseId) || !String.Equals(Convert.ToString(responseId), id.ToString()))
                continue;
            var error = Child(packet, "error");
            if (error != null)
            {
                string message = Text(error, "message") ?? "查询失败";
                throw new InvalidOperationException("Codex 未能验证该对话：" + Brief(message));
            }
            return Child(packet, "result");
        }
    }

    internal static async Task<DeliveryReceipt> SendAsync(string cli, ChatTarget target)
    {
        if (target.Host != "local")
            throw new ArgumentException("该对话不在本机，无法使用本地 Codex 队列。");

        CommandResult result;
        try
        {
            // The target is a validated UUID, and the message is fixed. No shell parses user input.
            result = await RunAsync(cli, "queue --thread " + target.Id + " --message \"" +
                DesktopConnection.Message + "\" --resume", 30000).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return new DeliveryReceipt(DeliveryState.Unconfirmed, "Codex 排队命令超时，可能已入队。请在原对话核对。");
        }

        if (result.ExitCode != 0)
            return new DeliveryReceipt(DeliveryState.Unconfirmed, "Codex 排队命令异常，请先核对原对话。" +
                (String.IsNullOrWhiteSpace(result.Error) ? "" : " " + Brief(result.Error)));

        // A running desktop can resume saved, unloaded chats through its queue-wake URI.
        // Queueing once and requesting a wake cannot add a second copy of the message.
        try
        {
            using (Process.Start(new ProcessStartInfo("codex://threads/wake/" + target.Id)
            {
                UseShellExecute = true
            })) { }
            return new DeliveryReceipt(DeliveryState.Queued, "已进入 Codex 队列，并向桌面端发出唤醒请求。");
        }
        catch (Exception error)
        {
            if (!(error is System.ComponentModel.Win32Exception || error is InvalidOperationException))
                throw;
            return new DeliveryReceipt(DeliveryState.Queued, "已进入 Codex 队列。系统未能发出桌面唤醒链接，请查看原对话。");
        }
    }

    private static ProcessStartInfo StartInfo(string cli, string arguments)
    {
        return new ProcessStartInfo(cli, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
    }

    private static async Task<CommandResult> RunAsync(string cli, string arguments, int timeout)
    {
        using (var process = Process.Start(StartInfo(cli, arguments)))
        {
            if (process == null)
                throw new IOException("无法启动 Codex 命令。");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            bool exited = await Task.Run(() => process.WaitForExit(timeout)).ConfigureAwait(false);
            if (!exited)
            {
                StopProcess(process);
                throw new TimeoutException();
            }
            var reads = Task.WhenAll(output, error);
            if (await Task.WhenAny(reads, Task.Delay(2000)).ConfigureAwait(false) != reads)
                throw new TimeoutException();
            return new CommandResult(process.ExitCode, output.Result, error.Result);
        }
    }

    private static void StopProcess(Process process)
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) { }
    }

    private static Dictionary<string, object> Child(Dictionary<string, object> parent, string key)
    {
        object value;
        return parent != null && parent.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
    }

    private static string Text(Dictionary<string, object> parent, string key)
    {
        object value;
        return parent != null && parent.TryGetValue(key, out value) ? value as string : null;
    }

    private static string Brief(string value)
    {
        value = value.Trim();
        return value.Length > 180 ? value.Substring(0, 180) + "…" : value;
    }

    private sealed class CommandResult
    {
        internal readonly int ExitCode;
        internal readonly string Output;
        internal readonly string Error;

        internal CommandResult(int code, string output, string error)
        {
            ExitCode = code;
            Output = output;
            Error = error;
        }
    }
}
