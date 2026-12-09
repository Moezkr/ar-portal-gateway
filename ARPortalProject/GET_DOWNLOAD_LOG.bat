@echo off
title AR Portal - download log from the phone
set PROJ=D:\vr ar project mobile app\ARPortalProject
set ADB="D:\Unity\Editors\6000.6.3f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
set OUT=%PROJ%\phone_download_log.txt
echo Phone must be plugged in (USB debugging ON). Reading the download log...
%ADB% start-server >nul 2>&1
%ADB% wait-for-device
echo ==== logcat (DownloadManager) ==== > "%OUT%"
%ADB% logcat -d -v time -s Unity:* | findstr /i "DownloadManager Exception Error" >> "%OUT%"
echo ==== app download_log.txt ==== >> "%OUT%"
%ADB% shell cat /sdcard/Android/data/com.arportal.gateway/files/download_log.txt >> "%OUT%" 2>&1
echo ==== network ==== >> "%OUT%"
%ADB% shell ping -c 4 207.180.237.3 >> "%OUT%" 2>&1
type "%OUT%"
echo.
echo Saved to phone_download_log.txt - tell Claude "log ready"
pause
