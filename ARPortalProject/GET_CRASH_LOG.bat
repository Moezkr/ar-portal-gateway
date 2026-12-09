@echo off
title Reading crash log from phone
set ADB="D:\Unity\Editors\6000.6.3f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
set OUT="D:\vr ar project mobile app\ARPortalProject\phone_crash_log.txt"
echo Connect the phone with USB (USB debugging ON) and accept the "Allow USB debugging" popup on the phone...
%ADB% start-server
%ADB% wait-for-device
%ADB% devices > %OUT%
%ADB% logcat -c
echo Launching the app on the phone...
%ADB% shell monkey -p com.arportal.gateway -c android.intent.category.LAUNCHER 1
timeout /t 15 /nobreak > nul
%ADB% logcat -d -v time >> %OUT%
%ADB% shell getprop ro.product.model >> %OUT%
%ADB% shell getprop ro.build.version.release >> %OUT%
echo DONE >> %OUT%
echo Done! Log saved to phone_crash_log.txt
timeout /t 5 > nul
