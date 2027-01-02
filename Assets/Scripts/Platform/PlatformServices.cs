using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Linghu.Platform
{
    public static class PlatformServiceFactory
    {
        public static IPlatformService CreateActive()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return new WebGlMiniGamePlatformService();
#elif UNITY_ANDROID || UNITY_IOS || UNITY_OPENHARMONY
            return new MobileNativePlatformService();
#elif UNITY_SWITCH || UNITY_PS5 || UNITY_GAMECORE
            return new ConsoleReservedPlatformService();
#else
            return new PcDesktopPlatformService();
#endif
        }

        public static IPlatformService[] CreateAllForVerification()
        {
            return new IPlatformService[]
            {
                new PcDesktopPlatformService(),
                new MobileNativePlatformService(),
                new WebGlMiniGamePlatformService(),
                new ConsoleReservedPlatformService()
            };
        }
    }

    public abstract class BasePlatformService : IPlatformService
    {
        public abstract PlatformCapabilities Capabilities { get; }

        public virtual PlatformAuthTicket AcquireLoginTicket(string fallbackUserId, string fallbackNickname)
        {
            string uid = string.IsNullOrWhiteSpace(fallbackUserId)
                ? $"{Capabilities.channelName}_{SystemInfo.deviceUniqueIdentifier.GetHashCode():x8}"
                : fallbackUserId;
            return new PlatformAuthTicket
            {
                platformId = Capabilities.channelName,
                userId = uid,
                nickname = string.IsNullOrWhiteSpace(fallbackNickname) ? uid : fallbackNickname,
                token = $"ticket_{Capabilities.channelName}_{uid}"
            };
        }

        public virtual System.Collections.IEnumerator Login(string userId, string nickname, Action<PlatformAuthTicket> done)
        {
            done(AcquireLoginTicket(userId, nickname));
            yield break;
        }

        public virtual bool ShareFriendRoomInvite(string roomId, string modeName)
        {
            if (string.IsNullOrWhiteSpace(roomId)) return false;
            if (!System.Text.RegularExpressions.Regex.IsMatch(roomId, @"^[1-9][0-9]{5}$")) return false;
            string link = "";
            if (Uri.TryCreate(Application.absoluteURL, UriKind.Absolute, out var page) &&
                (page.Scheme == "https" || page.IsLoopback))
                link = " " + page.GetLeftPart(UriPartial.Path) + "?room=" + roomId;
            string label = modeName == "workshop_puzzle" ? "挑战码" : "房间码";
            GUIUtility.systemCopyBuffer = $"《灵葫大作战》{label} {roomId}{link}";
            return true;
        }

        public virtual bool RequestFairPurchase(string skuOrItemId, int expectedJadePrice, int combatBonus, bool isGacha, out string receiptId, out string error)
        {
            receiptId = "";
            if (combatBonus != 0)
            {
                error = "Blocked: Pay-to-Win item (combat_bonus != 0) violates fair-play redline.";
                return false;
            }
            if (isGacha)
            {
                error = "Blocked: Gacha item violates fair-play redline.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(skuOrItemId) || expectedJadePrice <= 0)
            {
                error = "Invalid SKU or price.";
                return false;
            }
            receiptId = $"rc_{Capabilities.channelName}_{Guid.NewGuid():N}";
            error = "";
            return true;
        }

        public virtual bool RequestVoluntaryRewardedAd(bool ownsPermanentAdFreeCard, out bool skippedViaAdFreeCard, out string status)
        {
            if (ownsPermanentAdFreeCard)
            {
                skippedViaAdFreeCard = true;
                status = "永久免广告特权卡生效：直接跳过广告领取外观奖励";
                return true;
            }
            skippedViaAdFreeCard = false;
            status = Capabilities.supportsVoluntaryRewardedAd
                ? "玩家主动触发激励视频完成（严禁强制插屏）"
                : "桌面/主机端无广告，直接进入纯外观与买断体系";
            return Capabilities.supportsVoluntaryRewardedAd;
        }

        public virtual bool SyncCloudSaveMetadata(int saveVersion, string summaryJson)
        {
            PlayerPrefs.SetInt($"lh_cloud_ver_{Capabilities.channelName}", saveVersion);
            PlayerPrefs.SetString($"lh_cloud_meta_{Capabilities.channelName}", summaryJson ?? "");
            PlayerPrefs.Save();
            return true;
        }

        public virtual void ReportAnalytics(string eventName, string payloadJson)
        {
            Debug.Log($"[LHPlatform:{Capabilities.channelName}] {eventName} {payloadJson}");
        }

        public virtual Rect GetSafeAreaNormalized()
        {
            float w = Mathf.Max(1f, Screen.width);
            float h = Mathf.Max(1f, Screen.height);
            Rect sa = Screen.safeArea;
            if (sa.width <= 0f || sa.height <= 0f) return new Rect(0f, 0f, 1f, 1f);
            return new Rect(sa.x / w, sa.y / h, sa.width / w, sa.height / h);
        }
    }

    /// <summary>PC / Desktop: Steam (incl. Steam Deck), WeGame, Epic, TapTap PC, itch.io.</summary>
    public sealed class PcDesktopPlatformService : BasePlatformService
    {
        public override PlatformCapabilities Capabilities => new PlatformCapabilities
        {
            runtimeBase = RuntimeBaseKind.PcDesktop,
            channelName = "pc_steam_wegame_epic",
            supportsKeyboardMouse = true,
            supportsGamepad = true,
            supportsTouchJoystick = false,
            usesWebSocketOnly = true,
            supportsBuyoutAndDlc = true,
            supportsVoluntaryRewardedAd = false,
            supportsPermanentAdFreeCard = false,
            requiresRemoteCdnBundles = false
        };
    }

    /// <summary>Native Mobile: TapTap, 好游快爆, Bilibili, 4399, App Store, Google Play, CN OEM Stores, HarmonyOS NEXT.</summary>
    public sealed class MobileNativePlatformService : BasePlatformService
    {
        public override PlatformCapabilities Capabilities => new PlatformCapabilities
        {
            runtimeBase = RuntimeBaseKind.MobileNative,
            channelName = "mobile_android_ios_harmony",
            supportsKeyboardMouse = false,
            supportsGamepad = true,
            supportsTouchJoystick = true,
            usesWebSocketOnly = true,
            supportsBuyoutAndDlc = false,
            supportsVoluntaryRewardedAd = true,
            supportsPermanentAdFreeCard = true,
            requiresRemoteCdnBundles = true
        };
    }

    /// <summary>WebGL / WASM MiniGames & Web: WeChat, Douyin, Kuaishou, QQ, Bilibili, Alipay, QuickGames, Discord, YouTube Playables, Poki, CrazyGames, Telegram.</summary>
    public sealed class WebGlMiniGamePlatformService : BasePlatformService
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern string LinghuWS_DetectRuntime();
        [DllImport("__Internal")] private static extern void LinghuLogin_Begin(string channel);
        [DllImport("__Internal")] private static extern string LinghuLogin_Poll();
#endif
        private readonly string _detectedChannel;

        public override System.Collections.IEnumerator Login(string userId, string nickname, Action<PlatformAuthTicket> done)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (_detectedChannel == "minigame_wechat" || _detectedChannel == "minigame_douyin")
            {
                LinghuLogin_Begin(_detectedChannel);
                float deadline = Time.realtimeSinceStartup + 12f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    var code = LinghuLogin_Poll();
                    if (code == null) continue;
                    done(new PlatformAuthTicket { platformId = _detectedChannel, token = code, nickname = nickname });
                    yield break;
                }
                done(default);
                yield break;
            }
#endif
            yield return base.Login(userId, nickname, done);
        }

        public WebGlMiniGamePlatformService()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            _detectedChannel = LinghuWS_DetectRuntime();
#else
            _detectedChannel = "webgl_minigame_bridge";
#endif
        }

        public override PlatformCapabilities Capabilities => new PlatformCapabilities
        {
            runtimeBase = RuntimeBaseKind.WebGlMiniGame,
            channelName = _detectedChannel,
            supportsKeyboardMouse = true,
            supportsGamepad = true,
            supportsTouchJoystick = true,
            usesWebSocketOnly = true,
            supportsBuyoutAndDlc = false,
            supportsVoluntaryRewardedAd = true,
            supportsPermanentAdFreeCard = true,
            requiresRemoteCdnBundles = true
        };
    }

    /// <summary>Console Reserved: Nintendo Switch / Switch 2, PS5, Xbox Series X|S (gamepad focus navigation).</summary>
    public sealed class ConsoleReservedPlatformService : BasePlatformService
    {
        public override PlatformCapabilities Capabilities => new PlatformCapabilities
        {
            runtimeBase = RuntimeBaseKind.ConsoleReserved,
            channelName = "console_switch_ps5_xbox",
            supportsKeyboardMouse = false,
            supportsGamepad = true,
            supportsTouchJoystick = false,
            usesWebSocketOnly = true,
            supportsBuyoutAndDlc = true,
            supportsVoluntaryRewardedAd = false,
            supportsPermanentAdFreeCard = false,
            requiresRemoteCdnBundles = false
        };

        public override Rect GetSafeAreaNormalized()
        {
            // Reserve 3% TV overscan margin on consoles.
            return new Rect(0.03f, 0.03f, 0.94f, 0.94f);
        }
    }
}
