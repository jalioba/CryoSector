using CryoSector.Core;
using CryoSector.Screens;
using Raylib_cs;

Engine.Init();
ScreenManager.Start(new MainMenuScreen());

while (!Engine.ShouldQuit)
{
    Raylib.BeginDrawing();
    Raylib.ClearBackground(Color.Black); // полосы по краям при другой пропорции окна
    Engine.BeginScaled();
    ScreenManager.Frame();
    Engine.EndScaled();
    Raylib.EndDrawing();
}

Engine.Shutdown();
