@echo off
title AR Portal - walking + door log
set PROJ=D:\vr ar project mobile app\ARPortalProject
set ADB="D:\Unity\Editors\6000.6.3f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
echo Saving the walking / camera log from the phone...
%ADB% logcat -d -v time -s Unity:* > "%PROJ%\walk_log_full.txt"
findstr /C:"[Steps]" /C:"[ARModeManager]" "%PROJ%\walk_log_full.txt" > "%PROJ%\walk_log.txt"
type "%PROJ%\walk_log.txt"
echo.
echo ================= FINISHED - tell Claude "walk log done" =================
pause
