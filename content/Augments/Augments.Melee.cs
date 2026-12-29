using TC2.Base.Components;

namespace TC2.Base
{
	public sealed partial class BaseMod
	{
		[Obsolete]
		private static void RegisterMeleeAugments(ref List<Augment.Definition> definitions)
		{
			definitions.Add(Augment.Definition.New<Melee.Data>
			(
				identifier: "melee.battering",
				category: "Melee",
				name: "Battering",
				description: "Greatly increases knockback.",

				can_add_simple: static (ref handle, augments) =>
				{
					return !augments.HasAugment(handle);
				},

				can_add: static (ref context, in data, ref handle, augments) =>
				{
					return !augments.HasAugment(handle);
				},

				apply_1: static (ref context, ref data, ref handle, augments) =>
				{
					data.knockback += (context.mass_new * 50.00f).Sqrt();

					switch (data.category)
					{
						case Melee.Category.Pointed:
						{
							data.knockback *= 1.45f;
							data.knockback_speed *= 1.25f;
							data.damage_base *= 1.10f;
							data.damage_bonus *= 0.90f;
							data.stun_multiplier *= 1.50f;
						}
						break;

						case Melee.Category.Bladed:
						{
							data.knockback *= 1.20f;
							data.damage_base *= 0.80f;
							data.damage_bonus *= 0.90f;
							data.stun_multiplier *= 1.20f;
						}
						break;

						case Melee.Category.Blunt:
						{
							data.knockback *= 1.75f;
							data.damage_base *= 1.10f;
							data.damage_bonus *= 1.40f;
							data.disarm_chance *= 1.40f;
							data.stun_multiplier *= 1.25f;
						}
						break;
					}

					ref var body = ref context.GetComponent<Body.Data>();
					if (body.IsNotNull())
					{
						body.mass_multiplier *= 1.30f;
					}

					foreach (ref var requirement in context.requirements_new)
					{
						if (requirement.type == Crafting.Requirement.Type.Resource)
						{
							requirement.amount *= 1.30f;
						}
						else if (requirement.type == Crafting.Requirement.Type.Work)
						{
							requirement.amount *= 1.10f;
						}
					}
				}
			));

			definitions.Add(Augment.Definition.New<Melee.Data>
			(
				identifier: "melee.hooking",
				category: "Melee",
				name: "Hooking",
				description: "Reverses the knockback by adding tiny hooks, along with increasing disarm chance.",

				can_add_simple: static (ref handle, augments) =>
				{
					return !augments.HasAugment(handle);
				},

				can_add: static (ref context, in data, ref handle, augments) =>
				{
					return !augments.HasAugment(handle);
				},

				apply_0: static (ref context, ref data, ref handle, augments) =>
				{
					data.knockback *= -0.75f;
					data.disarm_chance += 0.02f;
					data.disarm_chance *= 1.35f;
				},

				apply_1: static (ref context, ref data, ref handle, augments) =>
				{
					foreach (ref var requirement in context.requirements_new)
					{
						if (requirement.type == Crafting.Requirement.Type.Resource)
						{
							requirement.amount *= 1.10f;
						}
						else if (requirement.type == Crafting.Requirement.Type.Work)
						{
							requirement.amount *= 1.30f;
						}
					}
				}
			));

			definitions.Add(Augment.Definition.New<Melee.Data>
			(
				identifier: "melee.spiked",
				category: "Melee",
				name: "Spiked",
				description: "Attaches a large spike to the item, increasing its damage and making it functionally similar to a pickaxe.",

				validate: static (ref context, in data, ref handle, augments) =>
				{
					ref var offset = ref handle.GetData<Vector2>();

					offset.Snap(0.125f, out offset);
					offset.ClampRef(-0.50f, 0.50f);
					// offset.X = Maths.Clamp(offset.X, -0.50f, 0.50f);
					// offset.Y = Maths.Clamp(offset.Y, -0.50f, 0.50f);

					return true;
				},

				can_add_simple: static (ref handle, augments) =>
				{
					return !augments.HasAugment(handle);
				},

				can_add: static (ref context, in data, ref handle, augments) =>
				{
					return !augments.HasAugment(handle) && data.category == Melee.Category.Blunt;
				},

				apply_0: static (ref context, ref data, ref handle, augments) =>
				{
					data.damage_type = Damage.Type.Pickaxe;
					data.damage_base += 75.00f;
					data.damage_bonus += data.damage_base * 0.10f;
					data.penetration = 0;
					data.hit_mask |= Physics.Layer.World;
				},

#if CLIENT
				draw_editor: static (ref context, in data, ref handle, augments) =>
				{
					ref var offset = ref handle.GetData<Vector2>();

					var size = GUI.Rm;
					size.X *= 0.50f;

					var dirty = false;
					dirty |= GUI.Picker("offset"u8, "Offset"u8, size: size, ref offset, min: new Vector2(-0.50f, -0.50f), max: new Vector2(0.50f, 0.50f));

					return dirty;
				},

				generate_sprite: static (ref context, in data, ref handle, augments, ref draw) =>
				{
					ref var offset = ref handle.GetData<Vector2>();
					draw.DrawSprite("augment.spike", Maths.Snap(data.hit_offset + offset, 0.125f), scale: new(1.00f, 1.00f), pivot: new(0.50f, 0.50f));
				},
#endif

				apply_1: static (ref context, ref data, ref handle, augments) =>
				{
					context.requirements_new.Merge(Crafting.Requirement.Resource("steel.ingot", 0.25f).WithFlags(Crafting.Requirement.Flags.Prerequisite | Crafting.Requirement.Flags.Compact));
				}
			));

			definitions.Add(Augment.Definition.New<Melee.Data>
			(
				identifier: "melee.longer_handle",
				category: "Melee",
				name: "Longer Handle",
				description: "Lengthens the handle of the weapon, allowing you to strike further with more power.",

				can_add_simple: static (ref handle, augments) =>
				{
					return augments.GetCount(handle) < 2 && !augments.HasAugment("melee.shorter_handle");
				},

				can_add: static (ref context, in data, ref handle, augments) =>
				{
					if (data.flags.HasAny(Melee.Flags.No_Handle)) return false;
					return augments.GetCount(handle) < 2 && !augments.HasAugment("melee.shorter_handle");
				},

				apply_0: static (ref context, ref data, ref handle, augments) =>
				{
					data.max_distance *= 1.20f;
					data.cooldown *= 1.10f;
					data.damage_base *= 1.12f;
					data.sound_pitch *= 0.97f;
					data.thickness *= 1.05f;
				},

				apply_1: static (ref context, ref data, ref handle, augments) =>
				{
					foreach (ref var requirement in context.requirements_new)
					{
						if (requirement.type == Crafting.Requirement.Type.Resource)
						{
							requirement.amount *= 1.10f;
						}
					}
				}
			));

			definitions.Add(Augment.Definition.New<Melee.Data>
			(
				identifier: "melee.shorter_handle",
				category: "Melee",
				name: "Shorter Handle",
				description: "Shortens the handle of the weapon, increasing the swing speed at cost of lower reach and reduced damage.",

				can_add_simple: static (ref handle, augments) =>
				{
					return augments.GetCount(handle) < 2 && !augments.HasAugment("melee.longer_handle");
				},

				can_add: static (ref context, in data, ref handle, augments) =>
				{
					if (data.flags.HasAny(Melee.Flags.No_Handle)) return false;
					return augments.GetCount(handle) < 2 && !augments.HasAugment("melee.longer_handle");
				},

				apply_0: static (ref context, ref data, ref handle, augments) =>
				{
					data.max_distance *= 0.80f;
					data.cooldown *= 0.90f;
					data.damage_base *= 0.90f;
					data.sound_pitch *= 1.08f;
					data.thickness *= 0.97f;
				},

				apply_1: static (ref context, ref data, ref handle, augments) =>
				{
					foreach (ref var requirement in context.requirements_new)
					{
						if (requirement.type == Crafting.Requirement.Type.Resource)
						{
							requirement.amount *= 0.95f;
						}
					}
				}
			));

			definitions.Add(Augment.Definition.New<Melee.Data>
			(
				identifier: "melee.uneven_strike",
				category: "Melee",
				name: "Uneven Strike",
				description: "Reduces base damage while increasing bonus damage and AoE.",

				can_add_simple: static (ref handle, augments) =>
				{
					return augments.GetCount(handle) < 2;
				},

				can_add: static (ref context, in data, ref handle, augments) =>
				{
					return augments.GetCount(handle) < 2;
				},

				apply_0: static (ref context, ref data, ref handle, augments) =>
				{
					//data.damage_bonus += Maths.Pow(data.damage_base * 0.80f, 0.80f);
					data.damage_base *= 0.81f;
					//data.damage_bonus *= 1.04f;
					data.primary_damage_multiplier *= 0.92f;
					data.secondary_damage_multiplier *= 1.11f;
				},

				apply_1: static (ref context, ref data, ref handle, augments) =>
				{
					data.aoe *= 1.10f;
					data.thickness *= 1.16f;
					data.damage_bonus += Maths.Pow(data.damage_base * 1.35f, 0.80f);
					data.damage_bonus *= 1.09f;
					data.damage_base *= 0.85f;

					if (augments.GetCount(handle) > 1)
					{
						data.flags.AddFlag(Melee.Flags.Friendly_Fire);
					}

					foreach (ref var requirement in context.requirements_new)
					{
						if (requirement.type == Crafting.Requirement.Type.Resource)
						{
							requirement.amount *= 1.20f;
						}
						else if (requirement.type == Crafting.Requirement.Type.Work)
						{
							requirement.amount *= 0.80f;
						}
					}
				}
			));

			definitions.Add(Augment.Definition.New<Melee.Data>
			(
				identifier: "melee.reliable_strike",
				category: "Melee",
				name: "Reliable Strike",
				description: "Converts part of the weapon's bonus damage into base damage.",

				can_add_simple: static (ref handle, augments) =>
				{
					return augments.GetCount(handle) < 2;
				},

				can_add: static (ref context, in data, ref handle, augments) =>
				{
					if (data.damage_bonus <= 0.00f) return false;
					return augments.GetCount(handle) < 2;
				},

				apply_0: static (ref context, ref data, ref handle, augments) =>
				{
					data.damage_base += Maths.Pow(data.damage_bonus * 0.85f, 0.85f);
					data.damage_bonus *= 0.55f;
					data.armor_pierce += Maths.Pow((data.damage_bonus + 60.00f) * 0.80f, 0.82f); //.SnapCeil(10);
					data.armor_pierce *= 1.09f;
					data.aoe *= 0.90f;
				},

				apply_1: static (ref context, ref data, ref handle, augments) =>
				{
					foreach (ref var requirement in context.requirements_new)
					{
						if (requirement.type == Crafting.Requirement.Type.Resource)
						{
							//requirement.amount *= 1.10f;
						}
						else if (requirement.type == Crafting.Requirement.Type.Work)
						{
							requirement.amount *= 1.20f;
							requirement.difficulty += 1;
						}
					}
				}
			));

			definitions.Add(Augment.Definition.New<Melee.Data>
			(
				identifier: "melee.hollowed",
				category: "Melee",
				name: "Hollowed",
				description: "Hollows out parts of the weapon, increasing swing speed, while also reducing damage, knockback and cost.",

				can_add_simple: static (ref handle, augments) =>
				{
					return !augments.HasAugment(handle);
				},

				can_add: static (ref context, in data, ref handle, augments) =>
				{
					if (data.category != Melee.Category.Blunt) return false;
					return !augments.HasAugment(handle);
				},

				apply_0: static (ref context, ref data, ref handle, augments) =>
				{
					data.damage_base *= 0.84f;
					data.damage_bonus *= 0.90f;
					data.knockback *= 0.30f;
					data.cooldown *= 0.75f;
					data.primary_damage_multiplier *= 0.77f;
					data.disarm_chance *= 0.92f;
				},

				apply_1: static (ref context, ref data, ref handle, augments) =>
				{
					//data.damage_base *= 0.84f;
					//data.damage_bonus *= 0.90f;
					//data.knockback *= 0.30f;
					//data.cooldown *= 0.75f;
					//data.primary_damage_multiplier *= 0.77f;
					//data.disarm_chance *= 0.92f;

					// TODO: This should reduce the weight as well
					ref var body = ref context.GetComponent<Body.Data>();
					if (body.IsNotNull())
					{
						body.mass_multiplier *= 0.70f;
					}

					foreach (ref var requirement in context.requirements_new)
					{
						if (requirement.type == Crafting.Requirement.Type.Resource)
						{
							requirement.amount *= 0.70f;
						}
						else if (requirement.type == Crafting.Requirement.Type.Work)
						{
							requirement.amount *= 1.70f;
							requirement.difficulty += 1;
							if (requirement.work.GetIdentifier() == "smithing")
							{
								requirement.difficulty += 3;
								requirement.amount += 100.00f;
							}
						}
					}
				}
			));

			definitions.Add(Augment.Definition.New<Melee.Data>
			(
				identifier: "melee.resourceful_sharpening",
				category: "Melee",
				name: "Resourceful Sharpening",
				description: "Sharpens the tool to render less of the struck material unusable, increasing resource yield.",

				can_add_simple: static (ref handle, augments) =>
				{
					return augments.GetCount(handle) <= 3;
				},

				can_add: static (ref context, in data, ref handle, augments) =>
				{
					return augments.GetCount(handle) <= 3 && (data.category == Melee.Category.Bladed || data.category == Melee.Category.Pointed) && (data.yield > 0.00f && data.yield < 1.50f);
				},

				apply_0: static (ref context, ref data, ref handle, augments) =>
				{
					data.damage_base *= 0.90f;
					data.damage_bonus *= 0.90f;
					data.terrain_damage_multiplier *= 1.08f;
					data.yield = Maths.Clamp(data.yield + 0.10f, 0.00f, 1.50f);
				},

				apply_1: static (ref context, ref data, ref handle, augments) =>
				{
					//foreach (ref var requirement in context.requirements_new)
					//{
					//	if (requirement.type == Crafting.Requirement.Type.Work)
					//	{
					//		requirement.amount *= 1.20f;
					//		requirement.difficulty += 3;
					//	}
					//}
				}
			));

			definitions.Add(Augment.Definition.New<Melee.Data>
			(
				identifier: "melee.toy_weapon",
				category: "Melee",
				name: "Toy Weapon",
				description: "Dulls the weapon to deal no damage.", // Currently this also reduces kockback to 0 cause knockback is bad and based on damage

				can_add_simple: static (ref handle, augments) =>
				{
					return !augments.HasAugment(handle);
				},

				can_add: static (ref context, in data, ref handle, augments) =>
				{
					return (data.damage_base > 0.00f || data.damage_bonus > 0.00f) && !augments.HasAugment(handle);
				},

				finalize: static (ref context, ref data, ref handle, augments) =>
				{
					data.damage_base = 0.00f;
					data.damage_bonus = 0.00f;

					return true;
				},

				apply_1: static (ref context, ref data, ref handle, augments) =>
				{
					foreach (ref var requirement in context.requirements_new)
					{
						if (requirement.type == Crafting.Requirement.Type.Work)
						{
							requirement.amount *= 0.70f;
						}
					}
				}
			));
		}
	}
}

