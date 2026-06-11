using System.Collections;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace KinkoCraft.FarmerOwl
{
	internal static class PluginMeta
	{
		public const string Guid = "KinkoCraft.FarmerOwl";
		public const string Name = "Farmer Owl";
		public const string Version = "1.0.0";
	}

	[BepInPlugin(PluginMeta.Guid, PluginMeta.Name, PluginMeta.Version)]
	public class FarmerOwlPlugin : BaseUnityPlugin
	{
		internal static ManualLogSource Log;

		private void Awake()
		{
			Log = Logger;

			// Patch each container by type. A bare PatchAll() skips classes whose
			// [HarmonyPatch] attributes live on the methods rather than the class —
			// which is the case here — so the patches must be applied explicitly.
			Harmony harmony = new Harmony(PluginMeta.Guid);
			harmony.PatchAll(typeof(ItemRegistrationPatch));
			harmony.PatchAll(typeof(PrefabPatch));
			harmony.PatchAll(typeof(HelperRoutingPatch));
			harmony.PatchAll(typeof(StateMachinePatch));

			StartCoroutine(RegisterLocalization());
			// A language switch releases and reloads every table, dropping our in-memory
			// entries — so re-register whenever the selected locale changes.
			LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
			Log.LogInfo($"{PluginMeta.Name} v{PluginMeta.Version} loaded.");
		}

		private void OnDestroy()
		{
			LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
		}

		private void OnLocaleChanged(Locale locale)
		{
			StartCoroutine(RegisterLocalization());
		}

		/// <summary>
		/// Registers our item / interactive names into the active Unity Localization
		/// tables. MUST run after the localization system has initialized — doing it in
		/// Awake (as naive attempts do) silently fails because GetTableAsync(...).Result
		/// is still null, which is exactly why the names showed up blank / as raw keys.
		/// </summary>
		private IEnumerator RegisterLocalization()
		{
			var init = LocalizationSettings.InitializationOperation;
			while (!init.IsDone)
			{
				yield return null;
			}

			Locale locale = LocalizationSettings.SelectedLocale;
			if (locale == null)
			{
				yield break;
			}

			var db = (LocalizedDatabase<StringTable, StringTableEntry>)(object)LocalizationSettings.StringDatabase;

			var itemTableOp = db.GetTableAsync("ItemData", locale);
			while (!itemTableOp.IsDone)
			{
				yield return null;
			}
			SetEntry(itemTableOp.Result, Ids.ItemNameKey, Ids.HouseName);
			SetEntry(itemTableOp.Result, Ids.ItemDescrKey, Ids.HouseDescr);

			var interactiveTableOp = db.GetTableAsync("Interactive", locale);
			while (!interactiveTableOp.IsDone)
			{
				yield return null;
			}
			SetEntry(interactiveTableOp.Result, Ids.OwlTitleKey, Ids.OwlName);
		}

		private static void SetEntry(StringTable table, string key, string value)
		{
			if (table == null)
			{
				return;
			}
			StringTableEntry entry = table.GetEntry(key);
			if (entry == null)
			{
				table.AddEntry(key, value);
			}
			else
			{
				entry.Value = value;
			}
		}
	}
}
