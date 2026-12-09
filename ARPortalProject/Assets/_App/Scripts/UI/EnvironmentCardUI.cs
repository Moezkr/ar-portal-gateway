using System;
using UnityEngine;
using UnityEngine.UI;

namespace ARPortal
{
    public class EnvironmentCardUI : MonoBehaviour
    {
        public Image cardBorderBg;
        public Image cardInnerBg;
        public RawImage thumbnailImage;
        public Text biomeBadgeText;
        public Text titleText;
        public Text descriptionText;
        public Text statusBadgeText;
        public Slider progressBar;
        public Text progressText;
        public Button selectCardButton;
        public Button downloadButton;
        public Text downloadButtonText;
        public Button enterButton;
        public Text enterButtonText;

        private EnvironmentInfo envInfo;
        private bool isDownloading = false;

        public string EnvId => envInfo != null ? envInfo.id : "";

        public void Bind(
            EnvironmentInfo info,
            Action<EnvironmentInfo> onSelect,
            Action<EnvironmentInfo, EnvironmentCardUI> onDownload,
            Action<EnvironmentInfo> onEnter)
        {
            envInfo = info;

            if (titleText != null) titleText.text = info.name;
            if (descriptionText != null) descriptionText.text = info.description;
            if (biomeBadgeText != null) biomeBadgeText.text = string.IsNullOrEmpty(info.biomeTag) ? "VR WORLD" : info.biomeTag;

            if (EnvironmentDownloadManager.Instance != null)
            {
                EnvironmentDownloadManager.Instance.FetchThumbnail(info.id, info.thumbnailFile, (tex) =>
                {
                    if (thumbnailImage != null && tex != null)
                    {
                        thumbnailImage.texture = tex;
                        thumbnailImage.color = Color.white;
                    }
                });
            }

            if (selectCardButton != null)
            {
                selectCardButton.onClick.RemoveAllListeners();
                selectCardButton.onClick.AddListener(() => onSelect?.Invoke(envInfo));
            }
            if (downloadButton != null)
            {
                downloadButton.onClick.RemoveAllListeners();
                downloadButton.onClick.AddListener(() => onDownload?.Invoke(envInfo, this));
            }
            if (enterButton != null)
            {
                enterButton.onClick.RemoveAllListeners();
                enterButton.onClick.AddListener(() => onEnter?.Invoke(envInfo));
            }

            RefreshDownloadState();
        }

        public void SetSelected(bool selected)
        {
            if (cardBorderBg != null)
            {
                cardBorderBg.color = selected
                    ? new Color(0.18f, 0.80f, 1.0f, 1.0f)
                    : new Color(0.16f, 0.22f, 0.34f, 0.85f);
            }
            if (cardInnerBg != null)
            {
                cardInnerBg.color = selected
                    ? new Color(0.10f, 0.14f, 0.24f, 1.0f)
                    : new Color(0.08f, 0.11f, 0.18f, 1.0f);
            }
        }

        public void RefreshDownloadState()
        {
            if (envInfo == null || isDownloading) return;

            bool downloadedVps = EnvironmentDownloadManager.Instance != null &&
                                 EnvironmentDownloadManager.Instance.IsEnvironmentDownloadedFromVPS(envInfo.bundleFile);
            bool availableOffline = EnvironmentDownloadManager.Instance != null &&
                                    EnvironmentDownloadManager.Instance.IsEnvironmentAvailableOffline(envInfo.bundleFile);

            if (statusBadgeText != null)
            {
                statusBadgeText.text = downloadedVps
                    ? $"VPS CACHED ({envInfo.sizeDisplay}) • Ready"
                    : (availableOffline ? $"INCLUDED IN APK ({envInfo.sizeDisplay}) • Offline Ready" : $"VPS Download: {envInfo.sizeDisplay}");
                statusBadgeText.color = (downloadedVps || availableOffline)
                    ? new Color(0.28f, 0.95f, 0.58f)
                    : new Color(0.55f, 0.85f, 1f);
            }

            if (progressBar != null) progressBar.gameObject.SetActive(false);
            if (progressText != null) progressText.gameObject.SetActive(false);

            // Always keep VPS Sync/Download clickable so user can pull OTA updates or test VPS download speed
            if (downloadButton != null)
            {
                downloadButton.interactable = true;
                var img = downloadButton.GetComponent<Image>();
                if (img != null)
                {
                    img.color = downloadedVps
                        ? new Color(0.14f, 0.42f, 0.28f, 0.95f)
                        : new Color(0.16f, 0.45f, 0.88f, 1.0f);
                }
            }
            if (downloadButtonText != null)
            {
                downloadButtonText.text = downloadedVps ? "VPS SYNCED" : $"VPS SYNC ({envInfo.sizeDisplay})";
            }
            if (enterButtonText != null)
            {
                enterButtonText.text = "OPEN PORTAL";
            }
        }

        public void SetDownloadingProgress(float progress, ulong bytes)
        {
            isDownloading = true;
            if (downloadButton != null) downloadButton.interactable = false;
            if (progressBar != null)
            {
                progressBar.gameObject.SetActive(true);
                progressBar.value = Mathf.Max(0.03f, Mathf.Clamp01(progress));
            }

            int pct = Mathf.RoundToInt(Mathf.Clamp01(progress) * 100f);
            string kbOrMb = bytes > 1024 * 1024
                ? $"{bytes / (1024f * 1024f):F1} MB"
                : $"{bytes / 1024f:F0} KB";

            if (progressText != null)
            {
                progressText.gameObject.SetActive(true);
                progressText.color = new Color(0.35f, 0.90f, 1.0f);
                progressText.text = $"Downloading VPS Pack: {pct}% ({kbOrMb})";
            }
            if (downloadButtonText != null)
            {
                downloadButtonText.text = $"LOADING {pct}%";
            }
        }

        public void SetDownloadFinished(bool success, string error = null)
        {
            isDownloading = false;
            if (success)
            {
                RefreshDownloadState();
            }
            else
            {
                if (downloadButton != null) downloadButton.interactable = true;
                if (downloadButtonText != null) downloadButtonText.text = "RETRY VPS";
                if (progressText != null)
                {
                    progressText.gameObject.SetActive(true);
                    progressText.color = new Color(1.0f, 0.42f, 0.42f);
                    progressText.text = $"Error: {error}";
                }
            }
        }
    }
}
