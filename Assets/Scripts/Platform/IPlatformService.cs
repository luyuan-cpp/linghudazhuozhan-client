using System;
using UnityEngine;

namespace Linghu.Platform
{
    public enum RuntimeBaseKind
    {
        PcDesktop,
        MobileNative,
        WebGlMiniGame,
        ConsoleReserved
    }

    [Serializable]
    public struct PlatformAuthTicket
    {
        public string platformId;
        public string userId;
        public string nickname;
        public string token;
    }

    [Serializable]
    public struct PlatformCapabilities
    {
        public RuntimeBaseKind runtimeBase;
        public string channelName;
        public bool supportsKeyboardMouse;
        public bool supportsGamepad;
        public bool supportsTouchJoystick;
        public bool usesWebSocketOnly;
        public bool supportsBuyoutAndDlc;
        public bool supportsVoluntaryRewardedAd;
        public bool supportsPermanentAdFreeCard;
        public bool requiresRemoteCdnBundles;
    }

    /// <summary>
    /// Unified cross-platform adapter isolating auth, friend invites, fair monetization checkout,
    /// voluntary rewarded ads (never forced interstitials), cloud save, and telemetry from core gameplay.
    /// </summary>
    public interface IPlatformService
    {
        PlatformCapabilities Capabilities { get; }
        PlatformAuthTicket AcquireLoginTicket(string fallbackUserId, string fallbackNickname);
        System.Collections.IEnumerator Login(string userId, string nickname, Action<PlatformAuthTicket> done);
        bool ShareFriendRoomInvite(string roomId, string modeName);
        bool RequestFairPurchase(string skuOrItemId, int expectedJadePrice, int combatBonus, bool isGacha, out string receiptId, out string error);
        bool RequestVoluntaryRewardedAd(bool ownsPermanentAdFreeCard, out bool skippedViaAdFreeCard, out string status);
        bool SyncCloudSaveMetadata(int saveVersion, string summaryJson);
        void ReportAnalytics(string eventName, string payloadJson);
        Rect GetSafeAreaNormalized();
    }
}
