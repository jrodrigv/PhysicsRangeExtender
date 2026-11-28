using System;
using System.Globalization;
using UnityEngine;

namespace PhysicsRangeExtender
{
    [KSPAddon(KSPAddon.Startup.Instantly, false)]
    public class PreSettings : MonoBehaviour
    {
        public static string SettingsConfigUrl = "GameData/PhysicsRangeExtender/settings.cfg";
        public static int GlobalRange { get; set; }

        public static float CamFixMultiplier { get; set; }

        public static bool ConfigLoaded { get; set; } = false;
        public static bool ModEnabled { get; set; }
        public static bool TerrainExtenderEnabled { get; set; }

        void Awake()
        {
            LoadConfig();
            ConfigLoaded = true;
        }

        public static void LoadConfig()
        {
            try
            {
                Debug.Log("[PhysicsRangeExtender]: Loading settings.cfg ==");

                ConfigNode fileNode = ConfigNode.Load(SettingsConfigUrl);
                if (!fileNode.HasNode("PreSettings")) return;

                ConfigNode settings = fileNode.GetNode("PreSettings");
                GlobalRange = int.Parse(settings.GetValue("GlobalRange"));
                if (!TryParseCamFixMultiplier(settings.GetValue("CamFixMultiplier"), out var multiplier))
                    throw new FormatException("Invalid CamFixMultiplier");
                CamFixMultiplier = multiplier;
                ModEnabled = bool.Parse(settings.GetValue("ModEnabled"));
                TerrainExtenderEnabled = bool.Parse(settings.GetValue("TerrainExtenderEnabled"));
            }
            catch (Exception ex)
            {
                Debug.Log("[PhysicsRangeExtender]: Failed to load settings config:" + ex.Message);
            }
        }

        internal static bool TryParseCamFixMultiplier(string value, out float multiplier)
        {
            return float.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out multiplier) ||
                   float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out multiplier);
        }

        public static void SaveConfig()
        {
            try
            {
                Debug.Log("[PhysicsRangeExtender]: Saving settings.cfg ==");
                ConfigNode fileNode = ConfigNode.Load(SettingsConfigUrl);
                if (!fileNode.HasNode("PreSettings")) return;
                ConfigNode settings = fileNode.GetNode("PreSettings");

                settings.SetValue("GlobalRange", GlobalRange);
                settings.SetValue("CamFixMultiplier", CamFixMultiplier.ToString("R", CultureInfo.InvariantCulture));
                settings.SetValue("ModEnabled", ModEnabled);
                settings.SetValue("TerrainExtenderEnabled", TerrainExtenderEnabled);
                fileNode.Save(SettingsConfigUrl);
            }
            catch (Exception ex)
            {
                Debug.Log("[PhysicsRangeExtender]: Failed to save settings config:" + ex.Message); throw;
            }
        }


    }
}
