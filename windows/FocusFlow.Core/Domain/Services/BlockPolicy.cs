namespace FocusFlow.Core.Domain.Services;

using FocusFlow.Core.Domain.Models;
using System.Text.RegularExpressions;

public static class BlockPolicy
{
    private static readonly IReadOnlyList<string> EssentialPackages = new[]
    {
        "com.android.systemui",
        "com.android.settings",
        "com.android.phone",
        "com.android.contacts",
        "com.google.android.gms",
        "com.google.android.gsf",
        "com.android.vending",
        "com.android.chrome",
        "com.microsoft.edge",
        "org.mozilla.firefox",
        "com.android.browser",
        "com.android.calculator2",
        "com.android.calendar",
        "com.android.camera",
        "com.android.gallery3d",
        "com.android.music",
        "com.android.soundrecorder",
        "com.android.deskclock",
        "com.android.providers.downloads",
        "com.android.providers.media",
        "com.android.providers.contacts",
        "com.android.providers.telephony",
        "com.android.inputmethod.latin",
        "com.google.android.inputmethod.latin",
        "com.android.keychain",
        "com.android.certinstaller",
        "com.android.pacprocessor",
        "com.android.proxyhandler",
        "com.android.sharedstoragebackup",
        "com.android.backupconfirm",
        "com.android.traceur",
        "com.android.shell",
        "com.android.defcontainer",
        "com.android.htmlviewer",
        "com.android.wallpaper.livepicker",
        "com.android.wallpaperbackup",
        "com.android.providers.userdictionary",
        "com.android.dreams.basic",
        "com.android.dreams.phototable",
        "com.android.managedprovisioning",
        "com.google.android.setupwizard",
        "com.android.provision",
        "com.android.cts.priv.ctsshim",
        "com.android.vpndialogs",
        "com.android.keyguard",
        "com.android.systemui.overlay",
        "com.android.internal.display.cutout.emulation.corner",
        "com.android.internal.display.cutout.emulation.double",
        "com.android.internal.display.cutout.emulation.tall",
        "com.android.internal.display.cutout.emulation.wide"
    };

    private static readonly IReadOnlyList<string> DefaultBlockedApps = new[]
    {
        "com.instagram.android",
        "com.whatsapp",
        "com.facebook.katana",
        "com.facebook.orca",
        "com.twitter.android",
        "com.snapchat.android",
        "com.zhiliaoapp.musically",
        "com.ss.android.ugc.trill",
        "com.discord",
        "com.reddit.frontpage",
        "com.pinterest",
        "com.linkedin.android",
        "com.spotify.music",
        "com.netflix.mediaclient",
        "com.amazon.mShop.android.shopping",
        "com.flipkart.android",
        "com.olacabs.customer",
        "com.ubercab",
        "com.swipay.mobile",
        "com.paytm",
        "com.phonepe.app",
        "com.google.android.apps.maps",
        "com.google.android.youtube",
        "com.google.android.apps.photos",
        "com.android.chrome"
    };

    public static bool ShouldBlock(string packageName, BlockPolicyConfig config)
    {
        if (IsEssential(packageName))
            return false;

        if (config.AllowedApps != null && config.AllowedApps.Contains(packageName, StringComparer.OrdinalIgnoreCase))
            return false;

        return config.Mode switch
        {
            BlockMode.ALL => true,
            BlockMode.SELECTED => config.BlockedApps?.Contains(packageName, StringComparer.OrdinalIgnoreCase) == true,
            BlockMode.EXCEPT_WHITELIST => config.AllowedApps == null || !config.AllowedApps.Contains(packageName, StringComparer.OrdinalIgnoreCase),
            _ => false
        };
    }

    public static bool IsYouTubeAllowed(string url, IReadOnlyList<string> allowlistPatterns)
    {
        if (allowlistPatterns == null || allowlistPatterns.Count == 0)
            return false;

        var uri = new Uri(url);
        if (!uri.Host.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) &&
            !uri.Host.Contains("youtu.be", StringComparison.OrdinalIgnoreCase))
            return true; // Not YouTube, allow

        foreach (var pattern in allowlistPatterns)
        {
            if (MatchesPattern(url, pattern))
                return true;
        }

        return false;
    }

    private static bool MatchesPattern(string url, string pattern)
    {
        if (pattern.StartsWith("channel:") || pattern.StartsWith("@"))
        {
            var channelId = pattern.StartsWith("channel:") ? pattern[8..] : pattern[1..];
            return url.Contains($"channel/{channelId}") || url.Contains($"@{channelId}") || url.Contains($"c/{channelId}");
        }
        else if (pattern.StartsWith("playlist:"))
        {
            var playlistId = pattern[9..];
            return url.Contains($"list={playlistId}");
        }
        else if (pattern.Contains("*"))
        {
            var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$";
            return Regex.IsMatch(url, regex, RegexOptions.IgnoreCase);
        }
        else
        {
            return url.Contains(pattern, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static bool IsEssential(string packageName)
    {
        return EssentialPackages.Contains(packageName, StringComparer.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<string> GetEssentialPackages() => EssentialPackages;

    public static IReadOnlyList<string> GetDefaultBlockedApps() => DefaultBlockedApps;

    public static BlockPolicyConfig GetDefaultConfig() => new BlockPolicyConfig
    {
        Mode = BlockMode.SELECTED,
        BlockedApps = DefaultBlockedApps,
        AllowedApps = Array.Empty<string>(),
        YouTubeAllowlistPatterns = Array.Empty<string>(),
        EnableBrowserExtension = true
    };
}