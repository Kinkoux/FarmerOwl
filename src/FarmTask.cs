using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace KinkoCraft.FarmerOwl
{
	/// <summary>One job for the owl to perform on one garden bed.</summary>
	public class FarmTask
	{
		public enum Kind
		{
			Plow,      // plow an abandoned bed
			Plant,     // plant a seed into a plowed bed
			Fertilize, // fertilize a plowed / growing bed
			Water,     // water a plowed / growing bed
			Harvest    // collect a grown plant
		}

		public readonly Vector3 movePos;
		public readonly GardenBed bed;
		public readonly Kind kind;
		public readonly Item item; // tool or seed consumed by the task (default for Fertilize/Harvest)

		public FarmTask(GardenBed bed, Kind kind, Item item = default)
		{
			this.bed = bed;
			this.kind = kind;
			this.item = item;
			movePos = ((Component)bed).transform.position;
		}
	}

	/// <summary>
	/// Decides the owl's next job. Scans every bed in priority order so the most
	/// valuable work (a ready harvest) is never starved by low-value work (watering)
	/// elsewhere in the garden:
	///   Harvest &gt; Plant &gt; Plow &gt; Fertilize &gt; Water.
	/// </summary>
	internal static class FarmScheduler
	{
		public static FarmTask GetNextTask(HelperCleaner owner)
		{
			GardenManager garden = GardenManager.Instance;
			if (garden == null || garden.gardenBeds == null)
			{
				return null;
			}

			ContainerNet container = ((HelperBase)owner).containerRef.containerNet;
			if (container == null)
			{
				return null;
			}

			List<Item> items = container.items.ToList();

			Item hoe = items.FirstOrDefault(IsHoe);
			Item seed = items.FirstOrDefault(IsPlantableSeed);
			Item wateringCan = items.FirstOrDefault(IsWateringCan);

			bool hasHoe = hoe.id != 0;
			bool hasSeed = seed.id != 0;
			bool hasWater = wateringCan.id != 0;
			bool hasCompost = container.GetItemAmount(Ids.Compost) != 0;
			bool canStore = !container.IsFull();

			if (!(hasHoe || hasSeed || hasWater || hasCompost || canStore))
			{
				return null;
			}

			GardenBed[] beds = garden.gardenBeds;

			if (canStore)
			{
				foreach (GardenBed bed in beds)
				{
					if (Active(bed) && bed.state.Value == GardenBed.State.PlantGrown && bed.currentSeedId.Value != 0)
					{
						return new FarmTask(bed, FarmTask.Kind.Harvest);
					}
				}
			}

			if (hasSeed)
			{
				foreach (GardenBed bed in beds)
				{
					if (Active(bed) && bed.state.Value == GardenBed.State.Plowed && bed.currentSeedId.Value == 0)
					{
						return new FarmTask(bed, FarmTask.Kind.Plant, seed);
					}
				}
			}

			if (hasHoe)
			{
				foreach (GardenBed bed in beds)
				{
					if (Active(bed) && bed.state.Value == GardenBed.State.Abandoned)
					{
						return new FarmTask(bed, FarmTask.Kind.Plow, hoe);
					}
				}
			}

			if (hasCompost)
			{
				foreach (GardenBed bed in beds)
				{
					if (Active(bed) && !bed.isFertilized.Value && Growable(bed))
					{
						return new FarmTask(bed, FarmTask.Kind.Fertilize);
					}
				}
			}

			if (hasWater)
			{
				foreach (GardenBed bed in beds)
				{
					if (Active(bed) && !bed.isWatered.Value && Growable(bed))
					{
						return new FarmTask(bed, FarmTask.Kind.Water, wateringCan);
					}
				}
			}

			return null;
		}

		private static bool Active(GardenBed bed)
		{
			return bed != null && !bed.isInactive.Value;
		}

		// Water / fertilize are only accepted by the game on a plowed or growing bed.
		private static bool Growable(GardenBed bed)
		{
			return bed.state.Value == GardenBed.State.Plowed || bed.state.Value == GardenBed.State.SeedPlanted;
		}

		public static bool IsHoe(Item item)
		{
			return item.amount > 0 && (item.dataId == Ids.Hoe || item.dataId == Ids.ProHoe);
		}

		public static bool IsWateringCan(Item item)
		{
			return item.dataId == Ids.WateringCan && item.charge > 0;
		}

		public static bool IsPlantableSeed(Item item)
		{
			return item.amount > 0 && GardenManager.Instance != null && GardenManager.Instance.IsSeed(item.dataId);
		}
	}
}
