@echo off
title Installing AR Portal on the phone
set ADB="D:\Unity\Editors\6000.6.3f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
set PROJ=D:\vr ar project mobile app\ARPortalProject
set APK=%PROJ%\Builds\AR_Portal_Dimension_Gateway_latest.apk
set OUT="%PROJ%\phone_test_log.txt"
echo Waiting for the phone (USB debugging ON, tap Allow on the phone if asked)...
%ADB% start-server >nul 2>&1
%ADB% wait-for-device
set TRY=0
:retry
set /a TRY+=1
timeout /t 3 /nobreak > nul
echo Installing the app (try %TRY%)...
%ADB% install -r "%APK%" > %OUT% 2>&1
type %OUT%
findstr /C:"Success" %OUT% > nul
if errorlevel 1 (
  if %TRY% LSS 5 goto retry
  echo INSTALL FAILED - tell Claude
  goto end
)
%ADB% logcat -c
%ADB% shell monkey -p com.arportal.gateway -c android.intent.category.LAUNCHER 1 >nul 2>&1
echo App started. Checking it does not crash (20 s)...
timeout /t 20 /nobreak > nul
%ADB% shell pidof com.arportal.gateway >> %OUT% 2>&1
%ADB% logcat -d -v time -s Unity:* CRASH:* AndroidRuntime:* DEBUG:* >> %OUT%
%ADB% exec-out screencap -p > "%PROJ%\phone_screen.png"
echo DONE >> %OUT%
:end
echo.
echo ================= FINISHED - tell Claude "done" =================
pause
