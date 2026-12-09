@echo off
title EnvBuilder - build the 2 download-only worlds (bundles, covers, walk maps, manifest)
rem Rebuilds everything the world server needs. Afterwards copy the results from
rem EnvBuilder\ServerData into ..\ServerData_To_Upload_To_VPS (see its README.md).
set PROJ=%~dp0
if "%PROJ:~-1%"=="\" set PROJ=%PROJ:~0,-1%
set UNITY="D:\Unity\Editors\6000.6.3f1\Editor\Unity.exe"
cd /d "%PROJ%"
if not exist "D:\Temp\UnityTmp" mkdir "D:\Temp\UnityTmp"
set TEMP=D:\Temp\UnityTmp
set TMP=D:\Temp\UnityTmp

echo [%time%] 1/4 Orbital Lab (scifi_space) ...
%UNITY% -batchmode -ignorecompilererrors -projectPath "%PROJ%" -buildTarget Android -executeMethod EnvBuilder.EnvBundleBuilder.BuildFromCommandLine -envId scifi_space -scene "Assets/SciFi_level_Pack1/SciFi_level_Pack1_demolevel.unity" -spawn "4.1,0,-1.3,-90" -quit -logFile "%PROJ%\build_scifi_space.log"

echo [%time%] 2/4 Modular Moon Base (scifi_base) ...
%UNITY% -batchmode -ignorecompilererrors -projectPath "%PROJ%" -buildTarget Android -executeMethod EnvBuilder.EnvBundleBuilder.BuildFromCommandLine -envId scifi_base -scene "Assets/SCI_FI_MODULAR/SCENES/Modular_Base_Demo1.unity" -spawn "14.24,0,3.05,-90" -quit -logFile "%PROJ%\build_scifi_base.log"

echo [%time%] 3/4 covers + wall/door walk maps ...
%UNITY% -batchmode -ignorecompilererrors -projectPath "%PROJ%" -buildTarget Android -executeMethod EnvBuilder.EnvExtras.BuildAllFromCommandLine -quit -logFile "%PROJ%\extras.log"

echo [%time%] 4/4 manifest.json ...
%UNITY% -batchmode -ignorecompilererrors -projectPath "%PROJ%" -buildTarget Android -executeMethod EnvBuilder.EnvBundleBuilder.WriteManifest -quit -logFile "%PROJ%\manifest.log"

echo.
echo Done. Results are in "%PROJ%\ServerData" (bundles, thumbnails, walk, manifest.json).
pause
