@echo off
title Building world bundle %1 - do not close
set UNITY="D:\Unity\Editors\6000.6.3f1\Editor\Unity.exe"
set PROJ=D:\vr ar project mobile app\EnvBuilder
set TEMP=D:\Temp\UnityTmp
set TMP=D:\Temp\UnityTmp
%UNITY% -batchmode -ignorecompilererrors -projectPath "%PROJ%" -buildTarget Android -executeMethod EnvBuilder.EnvBundleBuilder.BuildFromCommandLine -envId %1 -scene %2 -quit -logFile "%PROJ%\build_%1.log"
