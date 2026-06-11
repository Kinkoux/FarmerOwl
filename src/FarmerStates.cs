using System;
using System.Collections;
using System.Reflection;
using DG.Tweening;
using Unity.Netcode;
using UnityEngine;

namespace KinkoCraft.FarmerOwl
{
	/// <summary>
	/// Base for all owl states. The routing patches use `is FarmerStateBase` to tell
	/// our owl apart from a vanilla cleaner, so every farmer state derives from this.
	/// </summary>
	public abstract class FarmerStateBase : StateBase<HelperCleanerStateMachine>
	{
		protected HelperCleaner Owner => stateMachine.Owner;
		protected HelperBase Helper => stateMachine.Owner;
		protected ContainerNet Container => ((HelperBase)stateMachine.Owner).containerRef.containerNet;

		protected FarmerStateBase(HelperCleanerStateMachine sm)
			: base(sm)
		{
		}

		protected void GoTo(StateBase<HelperCleanerStateMachine> next) => stateMachine.ChangeState(next);

		public override void ExecutePerFrame() => Owner.SetAnimatorMoveSpeed();

		public override void OnExit()
		{
		}

		public override void ExecutePerSecond()
		{
		}
	}

	// ------------------------------------------------------------------
	// Idle: pick the next job, or head home if there is nothing to do.
	// ------------------------------------------------------------------
	public class FarmerIdleState : FarmerStateBase
	{
		private readonly FarmTask presetTask;

		public FarmerIdleState(HelperCleanerStateMachine sm, FarmTask presetTask = null)
			: base(sm)
		{
			this.presetTask = presetTask;
		}

		public override void OnEnter()
		{
			FarmTask task = presetTask ?? FarmScheduler.GetNextTask(Owner);
			if (task != null)
			{
				GoTo(new FarmerMoveToBedState(stateMachine, task));
			}
			else
			{
				GoTo(new FarmerReturnHomeState(stateMachine));
			}
		}
	}

	// ------------------------------------------------------------------
	// MoveToBed: walk to the bed, then start working it.
	// ------------------------------------------------------------------
	public class FarmerMoveToBedState : FarmerStateBase
	{
		private readonly FarmTask task;
		private Vector3 movePos;

		public FarmerMoveToBedState(HelperCleanerStateMachine sm, FarmTask task)
			: base(sm)
		{
			this.task = task;
			movePos = task.movePos;
		}

		public override void OnEnter()
		{
			Owner.OnDespawn += Unsubscribe;
			FurnitureManager.Instance.OnFurniturePlaced += OnFurniturePlaced;
		}

		public override void OnExit()
		{
			Unsubscribe();
		}

		private void Unsubscribe()
		{
			FurnitureManager.Instance.OnFurniturePlaced -= OnFurniturePlaced;
			Owner.OnDespawn -= Unsubscribe;
		}

		// Placing furniture can change the navmesh; recompute a reachable point.
		private void OnFurniturePlaced() => ((MonoBehaviour)Owner).StartCoroutine(Recalculate());

		private IEnumerator Recalculate()
		{
			yield return new WaitForSeconds(1f);
			if (HelpersManager.Instance.GetReachablePointOnNavMesh(Helper, movePos, out Vector3 point))
			{
				movePos = point;
			}
		}

		public override void ExecutePerFrame()
		{
			Owner.SetAnimatorMoveSpeed();
			float dist = Vector2.Distance(FlatDistanceExtension.xz(((Component)Owner).transform.position), FlatDistanceExtension.xz(movePos));
			if (dist <= ((HelperBase)Owner).targetDetectDistance)
			{
				GoTo(new FarmerWorkState(stateMachine, task));
			}
		}

		public override void ExecutePerSecond()
		{
			if (Owner.CanMove())
			{
				((HelperBase)Owner).agent.SetDestination(movePos);
			}
		}
	}

	// ------------------------------------------------------------------
	// Work: perform one action on the bed, then return to Idle.
	// ------------------------------------------------------------------
	public class FarmerWorkState : FarmerStateBase
	{
		private static int _plowHits = -1;

		private readonly FarmTask task;

		public FarmerWorkState(HelperCleanerStateMachine sm, FarmTask task)
			: base(sm)
		{
			this.task = task;
		}

		public override void OnEnter()
		{
			((HelperBase)Owner).animator.SetBool("Cleanup", true);
			((HelperBase)Owner).agent.isStopped = true;

			IEnumerator routine = task.kind switch
			{
				FarmTask.Kind.Plow => PlowRoutine(task.bed, task.item),
				FarmTask.Kind.Plant => PlantRoutine(task.bed, task.item),
				FarmTask.Kind.Fertilize => FertilizeRoutine(task.bed),
				FarmTask.Kind.Water => WaterRoutine(task.bed, task.item),
				FarmTask.Kind.Harvest => HarvestRoutine(task.bed),
				_ => throw new NotImplementedException("Unknown farm task kind"),
			};

			((MonoBehaviour)Owner).StartCoroutine(routine);
			ShortcutExtensions.DOLookAt(((Component)Owner).transform, ((Component)task.bed).transform.position, 0.5f, (AxisConstraint)4, null);
		}

		public override void OnExit()
		{
			((Behaviour)((HelperBase)Owner).agent).enabled = true;
			((HelperBase)Owner).agent.isStopped = false;
			((HelperBase)Owner).animator.SetBool("Cleanup", false);
		}

		private IEnumerator PlowRoutine(GardenBed bed, Item hoe)
		{
			if (bed.state.Value == GardenBed.State.Abandoned && !bed.isInactive.Value)
			{
				// Pass the bed's full hit count so plowing finishes in one action,
				// without globally lowering the hit count (which would also speed up
				// the human player's hoe).
				bed.PlowBedServerRpc((byte)PlowHits());
				ConsumeDurability(hoe.id);
				yield return new WaitForSeconds(1f);
			}
			Done();
		}

		private IEnumerator PlantRoutine(GardenBed bed, Item seed)
		{
			if (bed.state.Value == GardenBed.State.Plowed
				&& bed.currentSeedId.Value == 0
				&& !bed.isInactive.Value
				&& Container.GetItemById(seed.id, out Item s, false)
				&& s.amount > 0
				&& GardenManager.Instance.IsSeed(s.dataId))
			{
				// Resolve the plant first: if there is no PlantData we must NOT set
				// currentSeedId, or the bed's OnSeedChanged would hit a null and the
				// plant would never grow.
				PlantData plant = GardenManager.Instance.GetPlantData(s.dataId);
				if (plant != null)
				{
					s.amount--;
					bed.rarity = s.rarity;
					if (s.amount == 0)
					{
						Container.RemoveItemById(s.id);
					}
					else
					{
						Container.SetItemById(s.id, s);
					}

					// Same order the game's PlantSeedServerRpc uses.
					bed.currentSeedId.Value = s.dataId;
					bed.remainingGrowTime = (int)plant.growTime;
					bed.state.Value = GardenBed.State.SeedPlanted;
					Game.Instance?.InvokeGameEvent(GameEvent.PlantSeed, s.dataId, 1);
					yield return new WaitForSeconds(1f);
				}
			}
			Done();
		}

		private IEnumerator FertilizeRoutine(GardenBed bed)
		{
			if (!bed.isFertilized.Value
				&& IsGrowable(bed)
				&& Container.GetItemAmount(Ids.Compost) != 0)
			{
				Container.RemoveAmount(Ids.Compost, 1);
				bed.isFertilized.Value = true;
				yield return new WaitForSeconds(1f);
			}
			Done();
		}

		private IEnumerator WaterRoutine(GardenBed bed, Item can)
		{
			if (!bed.isWatered.Value
				&& IsGrowable(bed)
				&& Container.GetItemById(can.id, out Item w, false)
				&& w.charge > 0)
			{
				// A watering can is a charge item: spend one charge, and only drop it
				// once empty (the owl can't refill it).
				if (w.charge > 1)
				{
					w.charge--;
					Container.SetItemById(w.id, w);
				}
				else
				{
					Container.RemoveItemById(w.id);
				}
				bed.isWatered.Value = true;
				yield return new WaitForSeconds(1f);
			}
			Done();
		}

		private IEnumerator HarvestRoutine(GardenBed bed)
		{
			if (bed.state.Value == GardenBed.State.PlantGrown
				&& bed.currentSeedId.Value != 0
				&& !bed.isInactive.Value)
			{
				PlantData plant = GardenManager.Instance.GetPlantData(bed.currentSeedId.Value);
				if (plant != null && plant.grownPlantItem != null)
				{
					ItemData grown = plant.grownPlantItem;
					Item produce = new Item(grown) { amount = plant.takeAmount };
					if (grown.hasRarity && bed.rarity != ItemData.Rarity.Undefined)
					{
						produce.rarity = bed.rarity;
					}
					// Fertilized beds yield 50% more (matches TakeGrownPlantServerRpc).
					if (!grown.quest && bed.isFertilized.Value)
					{
						produce.amount = (ushort)Mathf.CeilToInt(1.5f * produce.amount);
					}

					// Store in the house; overflow drops by the bed so nothing is lost.
					Container.AddNewItem(produce, ((Component)bed).transform.position);
					bed.state.Value = GardenBed.State.Abandoned;
					Game.Instance?.InvokeGameEvent(GameEvent.TakePlant, grown.id, 1);
					yield return new WaitForSeconds(1f);
				}
			}
			Done();
		}

		private static bool IsGrowable(GardenBed bed)
		{
			return !bed.isInactive.Value
				&& (bed.state.Value == GardenBed.State.Plowed || bed.state.Value == GardenBed.State.SeedPlanted);
		}

		private void ConsumeDurability(uint toolId)
		{
			if (Container.GetItemById(toolId, out Item tool, false)
				&& ItemManager.Instance.GetItemData(tool.dataId, out ItemData data))
			{
				if (tool.durability > data.durabilityPerHit)
				{
					tool.durability -= data.durabilityPerHit;
					Container.SetItemById(tool.id, tool);
				}
				else
				{
					Container.RemoveItemById(tool.id);
				}
			}
		}

		// How many hoe hits a bed needs, read once from the game (default 2).
		private static int PlowHits()
		{
			if (_plowHits > 0)
			{
				return _plowHits;
			}
			_plowHits = 2;
			GardenBed[] beds = GardenManager.Instance?.gardenBeds;
			if (beds != null && beds.Length > 0)
			{
				FieldInfo f = typeof(GardenBed).GetField("targetHoeHitCount", BindingFlags.Instance | BindingFlags.NonPublic);
				if (f != null)
				{
					_plowHits = Mathf.Clamp((int)f.GetValue(beds[0]), 1, 100);
				}
			}
			return _plowHits;
		}

		private void Done() => GoTo(new FarmerIdleState(stateMachine));
	}

	// ------------------------------------------------------------------
	// ReturnHome: walk back to the owl house when there is no work.
	// ------------------------------------------------------------------
	public class FarmerReturnHomeState : FarmerStateBase
	{
		public FarmerReturnHomeState(HelperCleanerStateMachine sm)
			: base(sm)
		{
		}

		public override void OnEnter() => ExecutePerSecond();

		public override void ExecutePerSecond()
		{
			if (Owner.CanMove() && ((Behaviour)((HelperBase)Owner).agent).isActiveAndEnabled)
			{
				((HelperBase)Owner).agent.SetDestination(((HelperBase)Owner).defaultPos);
			}
			if (Vector3.Distance(((Component)Owner).transform.position, ((HelperBase)Owner).defaultPos) <= ((HelperBase)Owner).targetDetectDistance)
			{
				GoTo(new FarmerNestState(stateMachine));
			}
		}
	}

	// ------------------------------------------------------------------
	// Nest: sit on the house; jump off when a job appears.
	// ------------------------------------------------------------------
	public class FarmerNestState : FarmerStateBase
	{
		private const float JumpDuration = 1.2f;

		private readonly bool jumpOnEnter;
		private bool jumped;
		private FarmTask pendingTask;

		public FarmerNestState(HelperCleanerStateMachine sm, bool jumpOnEnter = true)
			: base(sm)
		{
			this.jumpOnEnter = jumpOnEnter;
		}

		public override void OnEnter()
		{
			((Behaviour)((HelperBase)Owner).agent).enabled = false;
			((HelperBase)Owner).animator.SetBool("NestSit", true);
			if (jumpOnEnter)
			{
				Jump(((HelperBase)Owner).defaultPos);
			}
			if (PlayerManager.Instance.isLocalPlayerSpawned)
			{
				SoundManager.Instance.PlayServerRpc((SoundEvent)8010, ((Component)Owner).transform.position, false, default(ServerRpcParams));
			}
		}

		public override void ExecutePerSecond()
		{
			if (!jumped && ((HelperBase)Owner).isActivated)
			{
				pendingTask = FarmScheduler.GetNextTask(Owner);
				if (pendingTask != null)
				{
					((MonoBehaviour)Owner).StartCoroutine(JumpOff());
				}
			}
		}

		private IEnumerator JumpOff()
		{
			jumped = true;
			Jump(((HelperBase)Owner).landingPos.position);
			((HelperBase)Owner).animator.SetBool("NestSit", false);
			if (PlayerManager.Instance.isLocalPlayerSpawned)
			{
				SoundManager.Instance.PlayServerRpc((SoundEvent)8000, ((Component)Owner).transform.position, false, default(ServerRpcParams));
			}
			yield return new WaitForSeconds(JumpDuration);
			((Behaviour)((HelperBase)Owner).agent).enabled = true;
			GoTo(new FarmerIdleState(stateMachine, pendingTask));
		}

		private void Jump(Vector3 endPos)
		{
			((HelperBase)Owner).networkAnimator.SetTrigger("Jump");
			ShortcutExtensions.DOJump(((Component)Owner).transform, endPos, 1f, 1, JumpDuration, false);
			ShortcutExtensions.DORotate(((Component)Owner).transform, ((HelperBase)Owner).defaultRot, JumpDuration, (RotateMode)0);
		}
	}
}
