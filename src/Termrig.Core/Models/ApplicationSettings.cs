namespace Termrig.Core.Models
{
    using System.Collections.Generic;

    /// <summary>Preferences shared by all terminal workspaces.</summary>
    public sealed class ApplicationSettings
    {
        public bool UpdateUnfocusedWindows { get; set; } = true;

        /// <summary>Identifiers of the most recently opened profiles, newest first.</summary>
        public List<string> RecentProfileIds { get; set; } = new List<string>();

        /// <summary>Copy these settings, so a failed save can leave the loaded settings untouched.</summary>
        /// <returns>Independent copy.</returns>
        public ApplicationSettings Clone()
        {
            return new ApplicationSettings
            {
                UpdateUnfocusedWindows = UpdateUnfocusedWindows,
                RecentProfileIds = new List<string>(RecentProfileIds ?? new List<string>())
            };
        }
    }
}
