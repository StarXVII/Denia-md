using System;
using UnityEngine;

namespace DeniaMd.Platform
{
    /// <summary>运行期平台信息（Unity 提供的真实环境）。</summary>
    public sealed class RuntimePlatformInfo : IPlatformInfo
    {
        public static readonly RuntimePlatformInfo Instance = new RuntimePlatformInfo();

        public HostOs Os
        {
            get
            {
                switch (Application.platform)
                {
                    case RuntimePlatform.WindowsPlayer:
                    case RuntimePlatform.WindowsEditor:
                        return HostOs.Windows;
                    case RuntimePlatform.OSXPlayer:
                    case RuntimePlatform.OSXEditor:
                        return HostOs.MacOS;
                    case RuntimePlatform.LinuxPlayer:
                    case RuntimePlatform.LinuxEditor:
                        return HostOs.Linux;
                    case RuntimePlatform.Android:
                        return HostOs.Android;
                    case RuntimePlatform.IPhonePlayer:
                        return HostOs.IOS;
                    default:
                        return HostOs.Unknown;
                }
            }
        }

        public string HomeDirectory
        {
            get
            {
                var home = GetEnvironmentVariable("HOME");
                if (!string.IsNullOrEmpty(home)) return home;

                // Windows
                var profile = GetEnvironmentVariable("USERPROFILE");
                if (!string.IsNullOrEmpty(profile)) return profile;

                var drive = GetEnvironmentVariable("HOMEDRIVE");
                var path = GetEnvironmentVariable("HOMEPATH");
                if (!string.IsNullOrEmpty(drive) && !string.IsNullOrEmpty(path)) return drive + path;

                return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
        }

        public string GetEnvironmentVariable(string name)
        {
            try { return Environment.GetEnvironmentVariable(name); }
            catch { return null; }
        }
    }
}
