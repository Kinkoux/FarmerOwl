using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace KinkoCraft.FarmerOwl
{
	/// <summary>Registers the Farmer Owl House as a buyable shop item (a green-tinted clone of the Cleaner House).</summary>
	public class ItemRegistrationPatch
	{
		[HarmonyPatch(typeof(ItemManager), "Awake")]
		[HarmonyPrefix]
		private static void AddFarmerOwlHouse(ItemManager __instance)
		{
			ItemData cleaner = __instance.itemDataHub.itemData.FirstOrDefault(d => d.id == Ids.CleanerHouse);
			if (cleaner == null)
			{
				FarmerOwlPlugin.Log.LogWarning("Cleaner House item not found; Farmer Owl House not registered.");
				return;
			}

			ItemData house = new ItemData
			{
				id = Ids.FarmerOwlHouse,
				name = Ids.ItemNameKey,
				itemDescription = Ids.ItemDescrKey,
				icon = cleaner.icon,
				type = ItemData.Type.Furniture,
				maxStack = 1,
				price = 1800,
				shopItem = true,
				levelDependant = 0, // always available in the shop (0 = no tavern-level gate). Was 3, which hid the house until tavern level 3 on fresh saves.
				collectiblePrefab = cleaner.collectiblePrefab,
				fpPrefab = cleaner.fpPrefab,
				tpPrefab = cleaner.tpPrefab,
				netPrefab = cleaner.netPrefab,
			};

			__instance.itemDataHub.itemData = __instance.itemDataHub.itemData.Append(house).ToArray();
			FarmerOwlPlugin.Log.LogInfo("Registered Farmer Owl House item.");
		}
	}

	/// <summary>
	/// Hijacks the cleaner prefab at spawn time to make the Farmer Owl: tints the
	/// house and owl green, marks the owl, and gives it the Farmer Owl title.
	/// Done with transpilers because the mod ships no assets of its own.
	/// </summary>
	public class PrefabPatch
	{
		private static readonly Color FarmerGreen = new Color(0.192f, 1f, 0.086f);

		private static CodeMatch InstantiateReturning(Type returnType)
		{
			return new CodeMatch(i =>
				i.opcode == OpCodes.Call
				&& (i.operand as MethodInfo)?.Name == "Instantiate"
				&& (i.operand as MethodInfo)?.ReturnType == returnType);
		}

		[HarmonyPatch(typeof(FurnitureManager), "OnNetworkSpawn")]
		[HarmonyTranspiler]
		private static IEnumerable<CodeInstruction> Furniture_OnNetworkSpawn(IEnumerable<CodeInstruction> instructions)
		{
			return new CodeMatcher(instructions)
				.MatchForward(false, InstantiateReturning(typeof(GameObject)))
				.InsertAndAdvance(
					new CodeInstruction(OpCodes.Ldloc_2),
					new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(SavedDevice), "itemDataId")),
					new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(PrefabPatch), nameof(InstantiateFurnitureOnLoad))))
				.RemoveInstruction()
				.Instructions();
		}

		// Free placement (drop anywhere). The placed Item is local 2.
		[HarmonyPatch(typeof(FurnitureManager), "PlaceFurnitureServerRpc", new[] { typeof(uint), typeof(Vector3), typeof(Quaternion), typeof(ServerRpcParams) })]
		[HarmonyTranspiler]
		private static IEnumerable<CodeInstruction> PlaceFurniture_Free(IEnumerable<CodeInstruction> instructions)
		{
			return RouteInstantiateThroughDataId(instructions);
		}

		// Slot placement (snap to a furniture place). Same shape — the placed Item is
		// also local 2 — so it routes through the same helper. Without this, an owl
		// house placed into a slot would stay a plain cleaner.
		[HarmonyPatch(typeof(FurnitureManager), "PlaceFurnitureServerRpc", new[] { typeof(uint), typeof(ushort), typeof(ServerRpcParams) })]
		[HarmonyTranspiler]
		private static IEnumerable<CodeInstruction> PlaceFurniture_Slot(IEnumerable<CodeInstruction> instructions)
		{
			return RouteInstantiateThroughDataId(instructions);
		}

		private static IEnumerable<CodeInstruction> RouteInstantiateThroughDataId(IEnumerable<CodeInstruction> instructions)
		{
			return new CodeMatcher(instructions)
				.MatchForward(false, InstantiateReturning(typeof(GameObject)))
				.InsertAndAdvance(
					new CodeInstruction(OpCodes.Ldloc_2),
					new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(Item), "dataId")),
					new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(PrefabPatch), nameof(InstantiateFurniture))))
				.RemoveInstruction()
				.Instructions();
		}

		[HarmonyPatch(typeof(HelperHouse), "OnNetworkSpawn")]
		[HarmonyTranspiler]
		private static IEnumerable<CodeInstruction> Helper_OnNetworkSpawn(IEnumerable<CodeInstruction> instructions)
		{
			return new CodeMatcher(instructions)
				.MatchForward(false, InstantiateReturning(typeof(HelperBase)))
				.InsertAndAdvance(
					new CodeInstruction(OpCodes.Ldarg_0),
					new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(HelperHouse), "furniture")),
					new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(PrefabPatch), nameof(InstantiateHelper))))
				.RemoveInstruction()
				.Instructions();
		}

		public static GameObject InstantiateFurnitureOnLoad(GameObject original, Vector3 pos, Quaternion rot, Transform parent, uint itemId)
		{
			GameObject go = UnityEngine.Object.Instantiate(original, pos, rot, parent);
			if (itemId == Ids.FarmerOwlHouse)
			{
				TintHouse(go);
			}
			return go;
		}

		public static GameObject InstantiateFurniture(GameObject original, Vector3 pos, Quaternion rot, uint itemId)
		{
			GameObject go = UnityEngine.Object.Instantiate(original, pos, rot);
			if (itemId == Ids.FarmerOwlHouse)
			{
				TintHouse(go);
			}
			return go;
		}

		// Returns HelperBase (not UnityEngine.Object) so the value stored back into
		// HelperHouse's HelperBase field is statically typed — verifiable IL.
		public static HelperBase InstantiateHelper(HelperBase original, Vector3 pos, Quaternion rot, Furniture source)
		{
			HelperBase owl = UnityEngine.Object.Instantiate(original, pos, rot);
			if (owl != null && source.itemData.id == Ids.FarmerOwlHouse)
			{
				TintSkinned(((Component)owl).transform.Find("HalloweenOwl_Gr/coat_low"));
				TintSkinned(((Component)owl).transform.Find("HalloweenOwl_Gr/hood_low"));
				owl.name = Ids.OwlMarker;
				((Component)owl).GetComponent<Interactive>().ObjectTitle = Ids.OwlTitleKey;
			}
			return owl;
		}

		private static void TintHouse(GameObject house)
		{
			Transform nest = house.transform.Find("Container/Owls_Nest/Owls_Nest/Owls_Nest");
			if (nest != null)
			{
				((Renderer)nest.GetComponent<MeshRenderer>()).material.color = FarmerGreen;
			}
			Furniture furniture = house.GetComponent<Furniture>();
			if (furniture != null && ItemManager.Instance.GetItemData(Ids.FarmerOwlHouse, out ItemData data))
			{
				furniture.itemData = data;
			}
		}

		private static void TintSkinned(Transform t)
		{
			SkinnedMeshRenderer renderer = t != null ? t.GetComponent<SkinnedMeshRenderer>() : null;
			if (renderer != null)
			{
				((Renderer)renderer).material.color = FarmerGreen;
			}
		}
	}

	/// <summary>Shared reflection into the (private) cleaner state machine.</summary>
	internal static class StateMachineAccess
	{
		private static readonly FieldInfo SmField = typeof(HelperCleaner).GetField("stateMachine", BindingFlags.Instance | BindingFlags.NonPublic);
		private static readonly FieldInfo IsTransition = typeof(HelperCleanerStateMachine).GetField("isTransition", BindingFlags.Instance | BindingFlags.NonPublic);
		private static readonly FieldInfo CurrentState = typeof(HelperCleanerStateMachine).GetField("<CurrentState>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
		private static readonly FieldInfo PreviousState = typeof(HelperCleanerStateMachine).GetField("<PreviousState>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);

		public static HelperCleanerStateMachine Of(HelperCleaner cleaner)
		{
			return SmField?.GetValue(cleaner) as HelperCleanerStateMachine;
		}

		// Reproduces HelperCleanerStateMachine.ChangeState for the one case the base
		// method refuses: transitioning while the owl is not activated.
		public static void ForceTransition(HelperCleanerStateMachine sm, StateBase<HelperCleanerStateMachine> newState)
		{
			sm.Owner.currentStateName = newState.GetType().Name;
			IsTransition.SetValue(sm, true);
			sm.CurrentState.OnExit();
			PreviousState.SetValue(sm, sm.CurrentState);
			CurrentState.SetValue(sm, newState);
			sm.CurrentState.OnEnter();
			IsTransition.SetValue(sm, false);
		}
	}

	/// <summary>
	/// Routes our owl through the farmer state machine. Every patch bails out unless
	/// the owl is on the server AND currently in a farmer state, so vanilla cleaners
	/// and remote clients are never affected.
	/// </summary>
	internal class HelperRoutingPatch
	{
		[HarmonyPatch(typeof(HelperCleaner), "OnNetworkSpawn")]
		[HarmonyPostfix]
		private static void OnNetworkSpawn(HelperCleaner __instance)
		{
			if (!__instance.IsServer || ((Component)__instance).gameObject.name != Ids.OwlMarker)
			{
				return;
			}
			HelperCleanerStateMachine sm = StateMachineAccess.Of(__instance);
			sm?.SetInitState(new FarmerNestState(sm, jumpOnEnter: false));
		}

		[HarmonyPatch(typeof(HelperCleaner), "Activate")]
		[HarmonyPrefix]
		private static bool Activate(HelperCleaner __instance)
		{
			if (!__instance.IsServer)
			{
				return true;
			}
			HelperCleanerStateMachine sm = StateMachineAccess.Of(__instance);
			if (sm == null || !(sm.CurrentState is FarmerStateBase))
			{
				return true;
			}
			((HelperBase)__instance).isActivated = true;
			if (sm.CurrentState is FarmerReturnHomeState)
			{
				sm.ChangeState(new FarmerIdleState(sm));
			}
			return false;
		}

		[HarmonyPatch(typeof(HelperCleaner), "Deactivate")]
		[HarmonyPrefix]
		private static bool Deactivate(HelperCleaner __instance)
		{
			if (!__instance.IsServer)
			{
				return true;
			}
			HelperCleanerStateMachine sm = StateMachineAccess.Of(__instance);
			if (sm == null || !(sm.CurrentState is FarmerStateBase))
			{
				return true;
			}
			// Change state while still "activated" so the base ChangeState allows it,
			// then mark deactivated.
			sm.ChangeState(new FarmerReturnHomeState(sm));
			HelpersManager.Instance.RemoveFromTaskList(__instance);
			((HelperBase)__instance).isActivated = false;
			return false;
		}

		[HarmonyPatch(typeof(HelperCleaner), "CheckContainerChanged")]
		[HarmonyPrefix]
		private static bool CheckContainerChanged(HelperCleaner __instance)
		{
			if (!__instance.IsServer)
			{
				return true;
			}
			HelperCleanerStateMachine sm = StateMachineAccess.Of(__instance);
			if (sm == null || !(sm.CurrentState is FarmerStateBase))
			{
				return true;
			}
			// The container changed (e.g. the player added seeds) while the owl was
			// walking to a bed — re-evaluate so it picks the best job for the new stock.
			if (sm.CurrentState is FarmerMoveToBedState)
			{
				sm.ChangeState(new FarmerIdleState(sm));
			}
			return false;
		}
	}

	/// <summary>
	/// The base ChangeState refuses to transition while the owl is not yet activated,
	/// unless the target is the cleaner's own nest state. Our nest state needs the
	/// same exemption — and ONLY that case, so vanilla transitions are untouched.
	/// </summary>
	internal class StateMachinePatch
	{
		[HarmonyPatch(typeof(HelperCleanerStateMachine), "ChangeState")]
		[HarmonyPrefix]
		private static bool ChangeState(HelperCleanerStateMachine __instance, StateBase<HelperCleanerStateMachine> newState)
		{
			if (!((HelperBase)__instance.Owner).isActivated && newState is FarmerNestState)
			{
				StateMachineAccess.ForceTransition(__instance, newState);
				return false;
			}
			return true;
		}
	}
}
