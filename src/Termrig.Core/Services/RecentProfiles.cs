namespace Termrig.Core.Services
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// Maintains the most-recently-opened profile list shown in the tray's Recent menu.
    /// </summary>
    public static class RecentProfiles
    {
        #region Public-Members

        /// <summary>
        /// Number of recent profiles kept.
        /// </summary>
        public const int MaximumCount = 5;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Move a profile to the front of the recent list.
        /// </summary>
        /// <param name="recentIds">Current list, newest first. May be null.</param>
        /// <param name="profileId">Profile that was just opened.</param>
        /// <returns>New list, newest first, without duplicates and at most <see cref="MaximumCount"/> long.</returns>
        public static List<string> Record(IEnumerable<string>? recentIds, string profileId)
        {
            if (String.IsNullOrWhiteSpace(profileId)) throw new ArgumentNullException(nameof(profileId));

            List<string> result = new List<string> { profileId };
            foreach (string id in recentIds ?? Enumerable.Empty<string>())
            {
                if (result.Count >= MaximumCount) break;
                if (String.IsNullOrWhiteSpace(id) || result.Contains(id, StringComparer.Ordinal)) continue;
                result.Add(id);
            }

            return result;
        }

        /// <summary>
        /// Drop identifiers of profiles that no longer exist.
        /// </summary>
        /// <param name="recentIds">Current list, newest first. May be null.</param>
        /// <param name="existingIds">Identifiers of profiles that exist.</param>
        /// <returns>Filtered list, order kept.</returns>
        public static List<string> Prune(IEnumerable<string>? recentIds, IEnumerable<string> existingIds)
        {
            HashSet<string> existing = new HashSet<string>(existingIds, StringComparer.Ordinal);
            return (recentIds ?? Enumerable.Empty<string>())
                .Where(id => existing.Contains(id))
                .Distinct(StringComparer.Ordinal)
                .Take(MaximumCount)
                .ToList();
        }

        #endregion
    }
}
