# World server (VPS) - how to set it up

The app does not contain most of its 3D worlds. It downloads them from a small web server.
This folder is **exactly what goes on that server**.

```
ServerData_To_Upload_To_VPS/
├── manifest.json        list of worlds the app shows (name, file, size, cover)
├── bundles/             one Unity AssetBundle per world (Android)
│   ├── fantasy_adventure.bundle   (also built into the APK)
│   ├── dark_city.bundle           (also built into the APK)
│   ├── winter_valley.bundle       (also built into the APK)
│   ├── rocky_desert.bundle        (also built into the APK)
│   ├── scifi_space.bundle         "Orbital Lab"        - download only
│   └── scifi_base.bundle          "Modular Moon Base"  - download only
├── thumbnails/          cover image of each world (menu cards)
└── walk/                wall/door maps: the player can only walk through doors
```

## 1. Prepare a Linux server (Ubuntu/Debian)

```bash
sudo apt update && sudo apt install -y nginx
sudo mkdir -p /var/www/ar-portal
```

Create `/etc/nginx/sites-available/ar-portal`:

```nginx
server {
    listen 80;
    server_name _;
    root /var/www/ar-portal;

    location / {
        add_header Access-Control-Allow-Origin *;
        add_header Accept-Ranges bytes;     # lets the app resume broken downloads
        try_files $uri =404;
    }
    location = /manifest.json {
        add_header Cache-Control "no-cache"; # app always sees the newest world list
    }
}
```

```bash
sudo ln -s /etc/nginx/sites-available/ar-portal /etc/nginx/sites-enabled/
sudo rm -f /etc/nginx/sites-enabled/default
sudo nginx -t && sudo systemctl reload nginx
```

## 2. Upload this folder

From Windows (PowerShell or the Git Bash), inside this folder:

```bash
scp -r manifest.json bundles thumbnails walk root@<SERVER_IP>:/var/www/ar-portal/
```

Check it: open `http://<SERVER_IP>/manifest.json` in a browser - you should see the world list.

## 3. Point the files and the app to YOUR server

1. In `manifest.json` change the two addresses to your server:
   `"baseUrl": "http://<SERVER_IP>/bundles/"` and `"thumbnailUrl": "http://<SERVER_IP>/thumbnails/"`
2. In the Unity project open
   `ARPortalProject/Assets/_App/Scripts/Download/EnvironmentDownloadManager.cs`
   and change `serverBaseUrl` and `manifestUrl` (lines ~37-38) to `http://<SERVER_IP>/...`
   (the same address appears in the offline fallback manifest further down that file,
   and in the "About" text in `UI/CarouselMenuUI.cs`).
3. Rebuild the APK with `ARPortalProject/BUILD_AND_INSTALL.bat`.

## Adding or removing a world

* Build the bundle, cover and walk map with the **EnvBuilder** Unity project
  (`EnvBuilder/BUILD_WORLD.bat <id> <scene path>`, then the `EnvExtras` step for covers/walk maps).
* Copy the new files into `bundles/`, `thumbnails/`, `walk/`, add an entry to `manifest.json`,
  upload again. No new APK is needed: the app reads the manifest at start-up.
* To remove a world, delete its entry from `manifest.json` and upload the manifest.

> Security: use SSH keys or a strong password on the server and never commit passwords.
> Android allows plain HTTP for this app; for a public release put the server behind HTTPS.
