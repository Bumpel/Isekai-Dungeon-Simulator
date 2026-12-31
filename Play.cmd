@echo off
rem Builds the game if needed and starts it. Set the variable GODOT to your own Godot 4.8 (.NET), or change the path here.
if not defined GODOT set "GODOT=D:\Godot_dotnet\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe"
cd /d "%~dp0"
dotnet build IsekaiDungeonSim.csproj -c Debug -v q --nologo || (pause & exit /b 1)
if not exist ".godot\imported" "%GODOT%" --headless --path . --import
"%GODOT%" --path . %*
