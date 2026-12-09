@echo off
title AR Portal - build + install (do not close)
set PROJ=D:\vr ar project mobile app\ARPortalProject
set ADB="D:\Unity\Editors\6000.6.3f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
set APK=%PROJ%\Builds\AR_Portal_Dimension_Gateway_latest.apk
echo.
echo [%time%] Step 1/2: building the app with Unity (10-20 min, the window stays quiet - that's normal)
echo running > "%PROJ%\build_log_status.txt"
"D:\Unity\Editors\6000.6.3f1\Editor\Unity.exe" -batchmode -projectPath "%PROJ%" -buildTarget Android -executeMethod ARPortal.Editor.APKBuilder.BuildAndroidAPK -quit -logFile "%PROJ%\build_log.log"
set BUILDCODE=%ERRORLEVEL%
echo exit %BUILDCODE% > "%PROJ%\build_log_status.txt"
if not exist "%APK%" (
  echo.
  echo [%time%] BUILD FAILED ^(exit %BUILDCODE%^) - tell Claude "build failed", it reads build_log.log
  goto end
)
echo [%time%] Build OK: %APK%
echo.
echo [%time%] Step 2/2: installing on the phone (plug it in with USB debugging ON)...
%ADB% start-server >nul 2>&1
%ADB% wait-for-device
%ADB% install -r "%APK%" > "%PROJ%\phone_test_log.txt" 2>&1
type "%PROJ%\phone_test_log.txt"
%ADB% logcat -c
%ADB% shell monkey -p com.arportal.gateway -c android.intent.category.LAUNCHER 1 >nul 2>&1
echo [%time%] App started on the phone. Waiting 20 s to check it does not crash...
timeout /t 20 /nobreak > nul
%ADB% shell pidof com.arportal.gateway >> "%PROJ%\phone_test_log.txt" 2>&1
%ADB% logcat -d -v time -s Unity:* CRASH:* AndroidRuntime:* DEBUG:* >> "%PROJ%\phone_test_log.txt"
%ADB% exec-out screencap -p > "%PROJ%\phone_screen.png"
echo DONE >> "%PROJ%\phone_test_log.txt"
echo [%time%] Installed and started. 
:end
echo.
echo ================= FINISHED - tell Claude "done" =================
pause
