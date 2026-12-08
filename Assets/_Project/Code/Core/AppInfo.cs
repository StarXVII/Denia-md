namespace DeniaMd.Core
{
    /// <summary>应用标识。窗口标题、安装包、数据目录都以这里为准。</summary>
    public static class AppInfo
    {
        public const string ProductName = "Denia-md";
        public const string CompanyName = "DeniaMd";
        public const string DisplayName = "Denia-md";

        /// <summary>语义化版本，发布时与 PlayerSettings.bundleVersion 同步。</summary>
        public const string Version = "0.1.0-dev";

        public const string RepositoryUrl = "https://github.com/DeniaMd/Denia-md";

        /// <summary>用户数据目录名（各平台统一）。</summary>
        public const string DataFolder = StorageLayout.AppFolderName;
    }
}
