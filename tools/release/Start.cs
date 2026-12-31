using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Isekai Dungeon Simulator")]
[assembly: System.Reflection.AssemblyVersion("0.3.0.0")]

/// <summary>Starts the engine with the game and the .NET runtime that lie beside it.</summary>
static class Start
{
    [STAThread]
    static void Main(string[] args)
    {
        string home = AppDomain.CurrentDomain.BaseDirectory;
        string engine = Path.Combine(home, "engine", "IsekaiDungeonSim.exe"), game = Path.Combine(home, "game");
        if (!File.Exists(engine) || !Directory.Exists(game))
        {
            MessageBox.Show("Some files are missing. Please unpack the whole folder and start the game from there.", "Isekai Dungeon Simulator");
            return;
        }
        var start = new ProcessStartInfo(engine) { UseShellExecute = false, WorkingDirectory = game };
        start.EnvironmentVariables["DOTNET_ROOT"] = Path.Combine(home, "dotnet");
        start.EnvironmentVariables["DOTNET_ROOT_X64"] = Path.Combine(home, "dotnet");
        start.EnvironmentVariables["DOTNET_MULTILEVEL_LOOKUP"] = "0";
        start.Arguments = "--path \"" + game + "\"";
        if (args.Length > 0) start.Arguments += " -- \"" + string.Join("\" \"", args) + "\"";
        try { Process.Start(start); }
        catch (Exception e) { MessageBox.Show("The game could not be started.\n\n" + e.Message, "Isekai Dungeon Simulator"); }
    }
}
