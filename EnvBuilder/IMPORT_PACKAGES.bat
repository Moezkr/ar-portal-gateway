@echo off
title Importing sci-fi packages into EnvBuilder - do not close
set UNITY="D:\Unity\Editors\6000.6.3f1\Editor\Unity.exe"
set PROJ=D:\vr ar project mobile app\EnvBuilder
set PKG=D:\vr ar project mobile app\new env
if not exist "D:\Temp\UnityTmp" mkdir "D:\Temp\UnityTmp"
set TEMP=D:\Temp\UnityTmp
set TMP=D:\Temp\UnityTmp
echo started > "%PROJ%\import_status.txt"
echo [1/4] SciFi Space Modular Level
%UNITY% -batchmode -ignorecompilererrors -projectPath "%PROJ%" -buildTarget Android -importPackage "%PKG%\SciFi Space Modular Level v1.0.unitypackage" -quit -logFile "%PROJ%\import_1.log"
echo 1 done >> "%PROJ%\import_status.txt"
echo [2/4] Sci-Fi Heavy Station Kit
%UNITY% -batchmode -ignorecompilererrors -projectPath "%PROJ%" -buildTarget Android -importPackage "%PKG%\Sci-Fi Heavy Station Kit base AUGMENTED v2.60.unitypackage" -quit -logFile "%PROJ%\import_2.log"
echo 2 done >> "%PROJ%\import_status.txt"
echo [3/4] Sci-Fi Facility Sector 43
%UNITY% -batchmode -ignorecompilererrors -projectPath "%PROJ%" -buildTarget Android -importPackage "%PKG%\Sci-Fi Facility Sector 43 v1.2.unitypackage" -quit -logFile "%PROJ%\import_3.log"
echo 3 done >> "%PROJ%\import_status.txt"
echo [4/4] Sci-Fi Modular Base
%UNITY% -batchmode -ignorecompilererrors -projectPath "%PROJ%" -buildTarget Android -importPackage "%PKG%\Sci-Fi Modular Base v1.0.unitypackage" -quit -logFile "%PROJ%\import_4.log"
echo 4 done >> "%PROJ%\import_status.txt"
echo Listing scenes...
%UNITY% -batchmode -ignorecompilererrors -projectPath "%PROJ%" -buildTarget Android -executeMethod EnvBuilder.EnvBundleBuilder.ListScenes -quit -logFile "%PROJ%\list.log"
echo ALL DONE >> "%PROJ%\import_status.txt"
