namespace TSMCBacktest;

static class Program
{
    static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        "TSMCBacktest_debug.log");

    [STAThread]
    static void Main()
    {
        // 清除舊 log
        try { File.WriteAllText(LogPath, $"=== 新的執行 {DateTime.Now} ===\r\n"); } catch { }

        WriteLog("Main() 進入");
        WriteLog($"OS: {Environment.OSVersion}");
        WriteLog($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        WriteLog($"Is64: {Environment.Is64BitProcess}");
        WriteLog($"WorkDir: {Environment.CurrentDirectory}");

        try
        {
            WriteLog("設定例外處理...");
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            Application.ThreadException += (s, e) =>
            {
                WriteLog($"[ThreadException] {e.Exception}");
                MessageBox.Show(e.Exception.ToString(), "ThreadException",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                WriteLog($"[UnhandledException] {e.ExceptionObject}");
                MessageBox.Show(e.ExceptionObject?.ToString() ?? "null", "UnhandledException",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            WriteLog("ApplicationConfiguration.Initialize()...");
            ApplicationConfiguration.Initialize();
            WriteLog("ApplicationConfiguration OK");

            WriteLog("new MainForm()...");
            var form = new MainForm();
            WriteLog("new MainForm() OK — 開始 Application.Run");

            Application.Run(form);
            WriteLog("Application.Run() 正常結束");
        }
        catch (Exception ex)
        {
            WriteLog($"[FATAL] {ex.GetType().Name}: {ex.Message}");
            WriteLog(ex.StackTrace ?? "no stack");
            if (ex.InnerException != null)
                WriteLog($"Inner: {ex.InnerException.Message}");

            MessageBox.Show(
                $"啟動失敗\n\n{ex.GetType().Name}:\n{ex.Message}\n\nInner: {ex.InnerException?.Message}\n\n詳細請看桌面 TSMCBacktest_debug.log",
                "FATAL ERROR", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        WriteLog("=== 程式結束 ===");
    }

    public static void WriteLog(string msg)
    {
        string line = $"[{DateTime.Now:HH:mm:ss.fff}] {msg}";
        try { File.AppendAllText(LogPath, line + "\r\n"); } catch { }
        Console.WriteLine(line);
        System.Diagnostics.Debug.WriteLine(line);
    }
}
