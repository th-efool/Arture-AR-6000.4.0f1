using System.Collections.Generic;
using UnityEngine;

namespace Arture.Spatial
{
    /// <summary>
    /// Optional project settings (Resources/SpatialSettings.asset; create via Assets ▸ Create ▸ Arture ▸ Spatial Settings).
    /// Without the asset the defaults below apply.
    /// </summary>
    [CreateAssetMenu(menuName = "Arture/Spatial Settings", fileName = "SpatialSettings")]
    public sealed class SpatialSettings : ScriptableObject
    {
        [Tooltip("Hosts the AI may open without asking (subdomains included). Anything else shows a Yes/No card first.")]
        public List<string> allowedHosts = new List<string>(WebPolicy.DefaultAllowedHosts);

        [Tooltip("Search page for 'search the web for ...'; the URL-encoded query is appended.")]
        public string searchUrlPrefix = "https://duckduckgo.com/?q=";

        [Tooltip("Allow Spatial_OpenWeb at all.")]
        public bool enableWeb = true;

        [Tooltip("Allow Spatial_ShowImage to search Wikimedia Commons (keyless) when no URL is given.")]
        public bool enableImageSearch = true;

        private static SpatialSettings _cached;

        public static SpatialSettings Load()
        {
            if (_cached != null) return _cached;
            _cached = Resources.Load<SpatialSettings>("SpatialSettings");
            if (_cached == null)
            {
                _cached = CreateInstance<SpatialSettings>();
                _cached.hideFlags = HideFlags.DontSave;
            }
            return _cached;
        }
    }
}
