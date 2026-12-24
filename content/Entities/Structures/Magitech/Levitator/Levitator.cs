
namespace TC2.Base.Components
{
	public static partial class Levitator
	{
		public partial struct Node
		{
			[Flags]
			public enum Flags: ushort
			{
				None = 0
			}

			public partial struct Setting
			{
				public byte index;
				public Keyboard.Key? key;
				public float? modifier;
			}

			[Editor.Picker.Direction(true, true)] public Vec2f dir;
			[Editor.Picker.Position(true)] public Vec2f offset;

			public float ratio;
			public float modifier;
			//public float modifier = 1.00f;

			public Levitator.Node.Flags flags;
			private ushort unused_01;
			public Keyboard.Key key;
		}

		[IComponent.Data(Net.SendType.Reliable, IComponent.Scope.Region), IComponent.With<Levitator.State>]
		public partial struct Data(): IComponent
		{
			[Flags]
			public enum Flags: uint
			{
				None = 0,

				Use_Analog = 1u << 0,
				//Enable_Damage = 1u << 1,

				//Hold_Shift = 1 << 0

				Faction = 1u << 8,

				No_Center_FX = 1u << 16,
				No_Editing = 1u << 17,
				No_GUI = 1u << 18
			}

			public float lerp_rate = 0.30f;
			public float efficiency = 0.60f;

			public Levitator.Data.Flags flags;
			public Levitator.Data.Flags flags_editable;

			public float particle_size = 1.00f;
			public float damage_mult;

			[Editor.Picker.Position(true)] public Vec2f offset;
			public FixedArray4<Levitator.Node> nodes;
		}

		[IComponent.Data(Net.SendType.Unreliable, IComponent.Scope.Region)]
		public partial struct State: IComponent
		{
			public FixedArray4<float> node_rates;

			[Asset.Ignore] public Vec2f current_direction;
			[Asset.Ignore] public Vec2f current_offset;
			[Asset.Ignore] public float current_force;
			[Asset.Ignore, Save.Ignore, Net.Ignore] public float next_linecast;
		}

		// TODO: add sync rate limiting
		public struct EditRPC: Net.IRPC<Levitator.Data>
		{
			public Levitator.Data.Flags? flags;
			public Levitator.Node.Setting node_edit;

#if SERVER
			public void Invoke(Net.IRPC.Context rpc, ref Levitator.Data data)
			{
				Assert.Check(data.flags.HasNone(Data.Flags.No_Editing));

				if (data.flags.HasAny(Data.Flags.Faction))
				{
					var h_faction = rpc.GetFactionHandle();
					var h_faction_sender = rpc.GetSenderFactionHandle();
					Assert.Check(h_faction_sender.CanAccess(h_faction));
				}

				var sync = false;

				//if (this.power.HasValue)
				//{
				//	//data.essence_available = Maths.Clamp01(this.power.Value);
				//	sync = true;
				//}

				//if (this.flags.HasValue)
				//{
				//	data.flags.TrySetFlagMasked(this.flags, data.flags_editable); // = (data.flags & ~data.flags_editable) | (this.flags.Value & data.flags_editable);
				//	sync = true;
				//}

				sync |= data.flags.TrySetFlagMasked(this.flags, data.flags_editable);

				ref var node = ref data.nodes[this.node_edit.index];
				if (node.ratio.IsNotNil())
				{
					sync |= node.key.TryChange(this.node_edit.key);
					sync |= node.modifier.TrySet(this.node_edit.modifier, 0.00f, 1.00f);

					//if (node_edit.key.HasValue)
					//{
					//	node.key = node_edit.key.Value;
					//	sync = true;
					//}
				}

				if (sync)
				{
					data.Sync(rpc.entity);
				}
			}
#endif
		}

		public static readonly BitField<Material.Type> hit_mask_materials = new BitField<Material.Type>
		(
			Material.Type.Foliage, Material.Type.Wood, Material.Type.Glass, Material.Type.Flesh, Material.Type.Fur, Material.Type.Gas, Material.Type.Soil,
			Material.Type.Leather, Material.Type.Powder, Material.Type.Paper, Material.Type.Egg, Material.Type.Ammo, Material.Type.Components, Material.Type.Concrete, Material.Type.Sand,
			Material.Type.Wood_Powder, Material.Type.Metal_Sheet, Material.Type.Fabric, Material.Type.Bramble, Material.Type.Insect, Material.Type.Tree
		);

		// TODO: this really needs to be cleaned up & optimized better - e.g. use GridCast to determine LineCast's max distance
		[Shitcode] // TODO: split this into two systems
		[ISystem.LateUpdate(ISystem.Mode.Single, ISystem.Scope.Region)]
		public static void OnUpdate(ref Region.Data region, ref XorRandom random, ISystem.Info info, Entity entity,
		[Source.Owned] in Transform.Data transform, [Source.Owned] in Control.Data control, [Source.Owned] ref Body.Data body,
		[Source.Owned] ref Levitator.Data levitator, [Source.Owned] ref Levitator.State levitator_state, [Source.Owned] ref Essence.Container.Data container)
		{
			ref readonly var kb = ref control.keyboard;
			ref var essence_data = ref container.h_essence.GetData();

			var force_total = Vec2f.Zero;
			var offset = Vec2f.Zero;
			var rate_total = 0.00f;
			var emit_total = 0.00f;

			var is_mirrored = float.IsNegative(transform.scale.GetParity());
			var count = 0;

			const bool draw_debug = false;

			for (var i = 0; i < levitator.nodes.Length; i++)
			{
				ref var node = ref levitator.nodes[i];
				if (node.key != 0)
				{
					var key = node.key;

					// TODO: dumb
					if (is_mirrored)
					{
						if (key.HasAny(Keyboard.Key.MoveLeft))
						{
							key.RemoveFlag(Keyboard.Key.MoveLeft);
							key.AddFlag(Keyboard.Key.MoveRight);
						}
						else if (key.HasAny(Keyboard.Key.MoveRight))
						{
							key.AddFlag(Keyboard.Key.MoveLeft);
							key.RemoveFlag(Keyboard.Key.MoveRight);
						}
					}

					//var force = node.dir * node.ratio * levitator.force_multiplier;
					//force_total += force;

#if SERVER
					if (draw_debug)
					{
						region.DrawDebugDir(transform.LocalToWorld(levitator.offset + node.offset), transform.LocalToWorldDirection(node.dir * node.ratio * node.modifier * 4), Color32BGRA.Yellow, 2.00f);
						region.DrawDebugCircle(transform.LocalToWorld(levitator.offset + node.offset), 0.125f, Color32BGRA.Yellow, 2.00f);
					}
#endif

					ref var node_rate = ref levitator_state.node_rates[i];
					node_rate = Maths.LerpFMA(node_rate, ((kb.GetKey(key, false) ? 1.00f : 0.00f) + (random.NextFloat01() * container.noise_current * 0.70f)).Clamp01(), levitator.lerp_rate);
					rate_total += node_rate * node.ratio * node.modifier;


					if (node_rate > 0.01f)
					{
						offset += node.offset;

						if (essence_data.IsNotNull())
						{
							//var modifier = Maths.Clamp(force_len * 0.05f, 0.30f, 1.00f);
							//var modifier2 = Maths.Clamp(force_len * 0.05f, 0.10f, 1.00f);


							var node_amount = container.available * node_rate * node.ratio * node.modifier;
							var force_local = node.dir * (node_amount * essence_data.emit_force) * levitator.efficiency;

							emit_total = node_amount;
							force_total += force_local;
							body.AddForceLocal(-force_local, node.offset + levitator.offset);

							var dir_world = transform.LocalToWorldDirection(node.dir.GetNormalized());

#if CLIENT
							var noise_x = Maths.WithSign(random.NextFloatRange(1.50f, 2), random.NextFloat());
							var noise_y = random.NextFloatRange(0.90f, 2) * 1.00f * 2;
							var noise_intensity = random.NextFloatRange(0.10f, 1.00f);

							var color = essence_data.color_emit;
							color = ColorBGRA.Lerp(color, Color32BGRA.White, random.NextFloatRange(0.00f, 0.50f));

							//region.DrawDebugText(transform.LocalToWorld(levitator.offset + node.offset + new Vector2(0, 3)), $"{node_amount:0}\n{node_rate:P2}\n{force_local:0.00}", Color32BGRA.White);

							Particle.Spawn(ref region, new Particle.Data()
							{
								texture = texture_glow,
								lifetime = random.NextFloatRange(0.10f, 0.50f) * (levitator.particle_size * 0.50f),
								pos = transform.LocalToWorld(levitator.offset + node.offset) + random.NextVector2(0.10f) - (dir_world * 0.50f),
								vel = dir_world * random.NextFloatRange(0.90f, 1.00f) * node_amount * 2.00f,
								force = random.NextUnitVector2Range(0, 8),
								//fps = random.NextByteRange(3, 5),
								stretch = new Vector2(noise_x, noise_y),
								rotation = ((Maths.pi * -0.50f) - (dir_world.GetAngleRadiansFast()) + random.NextFloatRange(-0.50f, 0.50f)) * -transform.scale.GetParity(),
								frame_count = 1,
								frame_count_total = 1,
								frame_offset = 0,
								scale = random.NextFloatRange(0.40f, 0.90f) * (Maths.PowFast(node_amount, 0.50f) * 0.50f) * node_rate * levitator.particle_size, //random.NextFloatRange(0.10f, 0.90f) * levitator.particle_size,
								angular_velocity = random.NextFloat(4.00f),
								growth = random.NextFloatRange(2.00f, 6.00f) * levitator.particle_size,
								drag = random.NextFloatRange(0.15f, 0.25f),
								color_a = ColorBGRA.Lerp(color, 0xffffffff, random.NextFloatRange(0.00f, 0.40f)) * random.NextFloatRange(0.50f, 2.50f),
								color_b = color.WithColorMult(0.10f),
								glow = 0.01f + (((0.50f + Maths.Abs(noise_intensity)) * 1.00f) * node_rate)
								//face_dir_ratio = 1.00f
							});
#endif
						}

						count++;
					}
				}
			}

			if (count > 0)
			{
				offset /= count;
			}

			offset += levitator.offset;
			//offset = offset.GetNormalized();
			emit_total *= levitator.efficiency;

			//var force_new_dir = force_new.GetNormalized(out var force_new_len);
			var force_total_dir = force_total.GetNormalized(out var force_total_len);

			levitator_state.current_direction = Maths.LerpFMA(levitator_state.current_direction, force_total_dir, 0.10f);
			levitator_state.current_offset = Maths.LerpFMA(levitator_state.current_offset, offset, 0.20f); // TODO: may be better to use SLerp here
			levitator_state.current_force = Maths.LerpFMA(levitator_state.current_force, force_total_len, levitator.lerp_rate);
			//levitator.force_multiplier = 0.00f;
			//container.rate = Maths.MoveTowards(container.rate, rate_total, levitator.lerp_rate);
			container.rate = rate_total.Clamp01();

			//emit * levitator.efficiency;

			//container.rate_speed = levitator.lerp_rate;

			//container.rate = Maths.NormalizeClamp(levitator_state.current_force, force_total_len);

#if SERVER
			if (draw_debug)
			{
				region.DrawDebugDir(transform.LocalToWorld(levitator_state.current_offset), transform.LocalToWorldDirection(levitator_state.current_direction), Color32BGRA.Green, 2.00f);
				region.DrawDebugCircle(transform.LocalToWorld(levitator_state.current_offset), 0.125f, Color32BGRA.Green, 2.00f);
			}
#endif

			if (essence_data.IsNotNull())
			{
				//levitator.force_multiplier = essence_data.force_emit * container.available;

				//if (heat_state.IsNotNull())
				//{
				//	heat_state.AddPower(container.GetEmittedEssenceAmount() * essence_data.heat_emit, info.DeltaTime);
				//}

				if (info.WorldTime >= levitator_state.next_linecast)
				{
#if SERVER
					if (levitator.damage_mult > 0.00f)
#endif
					{
						var dir = levitator_state.current_direction.GetNormalized(); //.GetNormalized(out var len);
						var force_len = levitator_state.current_force * 0.005f * 0.10f;
						//App.WriteLine(force_len);
						if (force_len > 4.00f)
						{

							var max_dist = 8.00f;

							//var radius = force_len.Sqrt();
							var force_len_sqrt = force_len.Sqrt();
							var radius = force_len_sqrt;

							var pos_a = transform.LocalToWorld(levitator_state.current_offset + (dir * 1.05f * radius));
							var pos_b = transform.LocalToWorld(levitator_state.current_offset + (dir * 1.05f * (radius + max_dist)));

#if SERVER
							if (draw_debug)
							{
								region.DrawDebugLine(pos_a, pos_b, Color32BGRA.Green, 8);
							}
#endif

							//var mask_materials_exclude = new BitField<Material.Type>(
							//	Material.Type.Asphalt, Material.Type.Brick_Metallic, Material.Type.Building, Material.Type.Building_Reinforced, Material.Type.Concrete, Material.Type.,
							//	Material.Type.Leather, Material.Type.Powder, Material.Type.Paper, Material.Type.Egg, Material.Type.Ammo, Material.Type.Components,
							//	Material.Type.Wood_Powder, Material.Type.Metal_Sheet, Material.Type.Fabric, Material.Type.Bramble, Material.Type.Insect, Material.Type.Tree);


							Span<LinecastResult> results = stackalloc LinecastResult[32];
							if (region.TryLinecastAll(world_position_start: pos_a, world_position_end: pos_b, radius: radius, hits: ref results, skip_inside: false,
							mask: Physics.Layer.Essence | Physics.Layer.Destructible | Physics.Layer.World,
							exclude: Physics.Layer.Tree | Physics.Layer.Building | Physics.Layer.Stored | Physics.Layer.Zone |
							Physics.Layer.Pipe | Physics.Layer.Belt | Physics.Layer.Conveyor | Physics.Layer.Bounds)) // | Physics.Layer.Ignore_Bullet | Physics.Layer.Ignore_Melee))
							{
								results.SortByDistance();

								foreach (ref var result in results)
								{
									//var dot = Vector2.Dot(dir, result.world_position - pos_a);
									//if (dot > 0.00f || result.alpha <= 0.00f) continue;
									//App.WriteValue(result.alpha);
									//if (result.layer.HasAny(Physics.Layer.Dynamic) && result.alpha <= -0.50f) continue;

									var alpha = Maths.Clamp01(1.50f - result.alpha);

#if SERVER
									//App.WriteValue(result.material_type);
									//if (result.material_type == Material.Type.Foliage || result.material_type == Material.Type.Wood || result.material_type == Material.Type.Glass || result.material_type == Material.Type.Flesh)
									if (hit_mask_materials.Has(result.material_type))
									{
					
										//var damage_vel = dir * force_len_sqrt * 2.50f;
										var impulse = (emit_total * essence_data.emit_force).SqrtSigned() * 10.00f;
										if (!impulse.IsRealNumber()) continue; // TODO: hack

										var damage = force_len * alpha * levitator.damage_mult * 5.00f;
										var vel_hit = -result.normal * force_len_sqrt * 2.50f;

										//App.WriteValue((impulse, damage, damage_vel));

										if (draw_debug) region.DrawDebugDir(result.world_position, vel_hit, color: Color32BGRA.Magenta, thickness: 4);
										if (draw_debug) region.DrawDebugCircle(result.world_position, 1.00f, Color32BGRA.Red, 4.00f);

										Damage.Hit(ent_attacker: entity, ent_owner: entity, ent_target: result.entity,
											position: result.world_position, velocity: vel_hit, normal: result.normal_raw, 
											damage_integrity: damage, damage_durability: damage * 0.75f, damage_terrain: damage * 0.50f,
											target_material_type: result.material_type, damage_type: Damage.Type.Shockwave,
											yield: 0.80f, size: 4.00f, stun: 2.50f, impulse: impulse, flags: Damage.Flags.No_Sound);
										
										//entity.Hit(entity, result.entity, result.world_position, dir2, -dir2, force_len * 50.00f * alpha, result.material_type, Damage.Type.Shockwave, terrain_damage_multiplier: 0.20f, size: 4.00f, knockback: 15.00f, speed: 30.00f);
									}
#endif

									if (result.layer.HasAny(Physics.Layer.World)) // | Physics.Layer.Essence))
									{
#if CLIENT
										for (var i = 0; i < 4; i++)
										{
											//var dir2 = i == 0 ? Vector2.Reflect(dir, result.normal) : result.normal.GetPerpendicular(random.NextBool(0.50f));
											var dir2 = result.normal.GetPerpendicular(i == 0);

											Particle.Spawn(ref region, new Particle.Data()
											{
												texture = texture_smoke,
												lifetime = random.NextFloatRange(0.50f, 1.00f) * levitator.particle_size,
												pos = result.world_position - (dir * 1),
												vel = dir2.RotateByRad(random.NextFloatRange(-0.10f, 0.10f)) * random.NextFloatRange(0.10f, 1.00f) * Maths.Max(len, 10.00f) * 3.00f,
												force = new Vector2(0.00f, -0.10f) + dir.RotateByRad(random.NextFloatRange(-1.00f, 1.00f)) * random.NextFloatRange(0.90f, 1.00f) * Maths.Max(len, 1.00f),
												fps = random.NextByteRange(3, 5),
												frame_count = 64,
												frame_count_total = 64,
												frame_offset = random.NextByteRange(0, 64),
												scale = random.NextFloatRange(0.70f, 0.90f) * levitator.particle_size,
												rotation = random.NextFloat(10.00f),
												angular_velocity = random.NextFloat(2.00f),
												growth = random.NextFloatRange(1.00f, 1.50f) * levitator.particle_size,
												drag = random.NextFloatRange(0.06f, 0.10f),
												color_a = new Color32BGRA((byte)(random.NextByteRange(100, 120) * alpha), 240, 240, 240),
												color_b = new Color32BGRA(0, 240, 240, 240)
											});
										}
#endif
										break;
									}
								}
							}
						}
					}

					levitator_state.next_linecast = info.WorldTime + random.NextFloatRange(0.10f, 0.15f);
				}
			}
		}

		//#if SERVER
		//		[ISystem.Event<Health.PostDamageEvent>(ISystem.Mode.Single, ISystem.Scope.Region)]
		//		public static void OnPostDamage(ISystem.Info info, Entity entity, ref Health.PostDamageEvent data, [Source.Owned] in Health.Data health, [Source.Owned] ref Levitator.Data levitator, [Source.Owned] ref Levitator.State levitator_state, [Source.Owned] in Transform.Data transform)
		//		{
		//			if (info.WorldTime >= levitator_state.next_boom)
		//			{
		//				var modifier = MathF.Pow(Maths.Clamp01(Maths.Min(1.00f - Maths.Min(health.integrity, health.durability), levitator.EssenceRate)), 2.00f);
		//				//App.WriteLine($"modifier: {modifier}");

		//				if (modifier >= 0.25f)
		//				{
		//					var random = XorRandom.New();
		//					if (random.NextBool(modifier))
		//					{
		//						levitator_state.next_boom = info.WorldTime + random.NextFloatRange(0.50f, 1.00f);

		//						ref var region = ref info.GetRegion();
		//						var prefab = Essence.GetEssencePrefab(Essence.Type.Motion);
		//						if (prefab.id != 0)
		//						{
		//							var amount = levitator.EssenceAvailable * Maths.Max(levitator.EssenceRate, modifier * modifier) * modifier;
		//							if (amount >= 5.00f)
		//							{
		//								region.SpawnPrefab(prefab, transform.position).ContinueWith(x =>
		//								{
		//									ref var essence_node = ref x.GetComponent<EssenceNode.Data>();
		//									if (!essence_node.IsNull())
		//									{
		//										essence_node.type = Essence.Type.Motion;
		//										essence_node.amount = amount;
		//										essence_node.stability = 0.00f;
		//										essence_node.volatility = 1.00f;

		//										essence_node.Sync(x);
		//									}
		//								});
		//							}
		//						}
		//					}
		//				}
		//			}
		//		}
		//#endif

		//[ISystem.PreUpdate.Reset(ISystem.Mode.Single, ISystem.Scope.Region)]
		//public static void UpdatePower(Entity entity, [Source.Owned, Pair.Component<Levitator.Data>] ref Inventory1.Data inventory, [Source.Owned] ref Levitator.Data levitator)
		//{
		//	//App.WriteLine("inv");
		//	Essence.IPowered.UpdateInventory(ref levitator, ref inventory);
		//	levitator.force_multiplier = Essence.force_per_motion_essence * levitator.EssenceAvailable;
		//}

		//#if SERVER
		//		[ISystem.Event<Health.PostDamageEvent>(ISystem.Mode.Single, ISystem.Scope.Region)]
		//		public static void OnPostDamage(ISystem.Info info, Entity entity, ref Health.PostDamageEvent data, [Source.Owned] in Transform.Data transform, [Source.Owned] ref Health.Data health, [Source.Owned] ref Levitator.Data levitator)
		//		{
		//			ref var region = ref info.GetRegion();

		//			//EssenceLeak.Create(entity, Essence.Type.Motion, transform.WorldToLocal(data.damage.world_position), (data.damage.normal - data.damage.direction) * 0.50f);
		//		}
		//#endif

#if CLIENT
		//[ISystem.GUI(ISystem.Mode.Single, ISystem.Scope.Region)]
		//public static void UpdateDebug(ISystem.Info info, Entity entity,
		//[Source.Owned] in Transform.Data transform, [Source.Owned] in Control.Data control, [Source.Owned] ref Body.Data body,
		//[Source.Owned] ref Levitator.Data levitator, [Source.Owned] ref Levitator.State levitator_state,
		//[Source.Owned, Pair.Component<Levitator.Data>] ref Sound.Emitter sound_emitter)
		//{
		//	return;

		//	ref readonly var kb = ref control.keyboard;

		//	var force = Vector2.Zero;

		//	var is_mirrored = float.IsNegative(transform.scale.GetParity());

		//	GUI.DrawLine(GUI.WorldToCanvas(transform.LocalToWorld(levitator_state.current_offset)), GUI.WorldToCanvas(transform.LocalToWorld(levitator_state.current_offset + levitator_state.current_direction)), 0xff00ff00, 2.00f);

		//	for (var i = 0; i < levitator.nodes.Length; i++)
		//	{
		//		ref var node = ref levitator.nodes[i];
		//		if (node.key != 0)
		//		{
		//			var key = node.key;
		//			if (is_mirrored)
		//			{
		//				if (key == Keyboard.Key.MoveLeft) key = Keyboard.Key.MoveRight;
		//				else if (key == Keyboard.Key.MoveRight) key = Keyboard.Key.MoveLeft;
		//			}

		//			if (kb.GetKey(key))
		//			{
		//				var dir = node.dir;

		//				var pos_a = transform.LocalToWorld(levitator.offset + node.offset);
		//				var pos_b = transform.LocalToWorld(levitator.offset + node.offset + (dir * 4.00f));

		//				GUI.DrawLine(GUI.WorldToCanvas(pos_a), GUI.WorldToCanvas(pos_b), 0xffff0000, 2.00f);
		//			}
		//		}
		//	}

		//	//GUI.DrawLine(GUI.WorldToCanvas(transform.LocalToWorld(new Vector2(0, 1.50f))), GUI.WorldToCanvas(transform.LocalToWorld(new Vector2(0, 1.50f)) + transform.LocalToWorldDirection(levitator_state.current_direction)), 0xffff0000, 2.00f, false);
		//}

		public static readonly Texture.Handle texture_smoke = "BiggerSmoke_Light";
		public static readonly Texture.Handle texture_spark = "essence.spark";
		public static readonly Texture.Handle texture_glow = "essence.glow";

		[ISystem.VeryLateUpdate(ISystem.Mode.Single, ISystem.Scope.Region)]
		public static void UpdateSprite(ref XorRandom random,
		[Source.Owned] in Levitator.Data levitator,
		[Source.Owned, Pair.Component<Levitator.Data>] ref Animated.Renderer.Data renderer)
		{
			renderer.offset = Vector2.Lerp(renderer.offset, levitator.offset + random.NextUnitVector2Range(0.03f, 0.05f), 0.50f);
		}

		[ISystem.VeryLateUpdate(ISystem.Mode.Single, ISystem.Scope.Region)]
		public static void UpdateEffects(ref Region.Data region, ref XorRandom random, Entity entity,
		[Source.Owned] in Transform.Data transform, [Source.Owned] ref Essence.Container.Data container,
		[Source.Owned] in Levitator.Data levitator, [Source.Owned] ref Levitator.State levitator_state)
		//[Source.Owned, Pair.Component<Levitator.Data>] ref Light.Data light)
		{
			ref var essence_data = ref container.h_essence.GetData();
			if (essence_data.IsNotNull())
			{
				var dir = levitator_state.current_direction;
				var dir_w = transform.LocalToWorldDirection(levitator_state.current_direction).GetNormalized();

				//var force_len = levitator_state.current_force * 0.001f * 0.10f;
				var force_len = container.available * container.rate_current * 0.50f;
				if (force_len > 0.50f)
				{
					var modifier = Maths.Clamp(force_len * 0.05f, 0.30f, 1.00f);
					var modifier2 = Maths.Clamp(force_len * 0.05f, 0.10f, 1.00f);

					var noise_x = Maths.WithSign(random.NextFloatRange(1.50f, 3), random.NextFloat());
					var noise_y = random.NextFloatRange(0.10f, 2) * modifier * 2;
					var noise_intensity = random.NextFloatRange(0.10f, 1.00f);

					var color = essence_data.color_emit;
					color = ColorBGRA.Lerp(color, ColorBGRA.White, random.NextFloatRange(0.00f, 0.50f));
					var color2 = essence_data.color_emit;



					//light.color = color;
					//light.intensity = ((0.50f + MathF.Abs(noise_intensity)) * 10.00f) * modifier;
					//light.scale = Vector2.Lerp(light.scale, new Vector2(2 + (4 * noise_x), 2 + (4 * noise_y)) * 0.50f * modifier, 1);
					//light.offset = levitator_state.current_offset + new Vector2(random.NextFloatRange(-0.50f, 0.50f), random.NextFloatRange(-0.50f, 0.50f));
					//light.rotation = ((MathF.PI * 0.50f) + (dir.GetAngleRadians()) + random.NextFloatRange(-0.20f, 0.20f)) * -transform.scale.GetParity();

					{
						Particle.Spawn(ref region, new Particle.Data()
						{
							texture = texture_smoke,
							lifetime = random.NextFloatRange(0.50f, 1.00f) * levitator.particle_size * modifier2,
							pos = transform.LocalToWorld(levitator_state.current_offset + (dir * Maths.Clamp(force_len, 2.00f, 3))) + random.NextVector2(0.40f),
							vel = dir_w.RotateByRad(random.NextFloatRange(-0.60f, 0.60f)) * random.NextFloatRange(0.90f, 1.00f) * Maths.Max(force_len, 10.00f) * 3.00f,
							force = new Vector2(0.00f, -0.10f) + dir_w.RotateByRad(random.NextFloatRange(-1.00f, 1.00f)) * random.NextFloatRange(0.90f, 1.00f) * Maths.Max(force_len, 1.00f),
							fps = random.NextByteRange(3, 5),
							frame_count = 64,
							frame_count_total = 64,
							frame_offset = random.NextByteRange(0, 64),
							scale = random.NextFloatRange(0.80f, 1.00f) * levitator.particle_size,
							rotation = random.NextFloat(10.00f),
							angular_velocity = random.NextFloat(2.00f),
							growth = random.NextFloatRange(1.00f, 1.50f) * levitator.particle_size,
							drag = random.NextFloatRange(0.09f, 0.15f),
							color_a = ColorBGRA.Lerp(new Color32BGRA(random.NextByteRange(50, 100), 240, 240, 240), color2, random.NextFloatRange(0.00f, 0.00f)),
							color_b = new Color32BGRA(0, 240, 240, 240)
						});
					}

					{
						Particle.Spawn(ref region, new Particle.Data()
						{
							texture = texture_spark,
							lifetime = random.NextFloatRange(0.10f, 0.20f) * levitator.particle_size * modifier2,
							pos = transform.LocalToWorld(levitator_state.current_offset) + random.NextVector2(0.70f),
							vel = dir_w.RotateByRad(random.NextFloatRange(-0.60f, 0.60f)) * random.NextFloatRange(0.90f, 1.00f) * Maths.Max(force_len, 10.00f) * 9.00f,
							force = new Vector2(0.00f, -0.10f) + dir_w.RotateByRad(random.NextFloatRange(-1.00f, 1.00f)) * random.NextFloatRange(0.90f, 1.00f) * Maths.Max(force_len, 1.00f),
							//fps = random.NextByteRange(3, 5),
							//stretch = new Vector2(0.1f,0.4f),
							frame_count = 1,
							frame_count_total = 1,
							frame_offset = 0,
							scale = random.NextFloatRange(0.10f, 0.90f) * levitator.particle_size,
							rotation = random.NextFloat(10.00f),
							angular_velocity = random.NextFloat(2.00f),
							growth = -0.50f,
							drag = random.NextFloatRange(0.07f, 0.15f),
							color_a = ColorBGRA.Lerp(color2, 0xffffffff, random.NextFloatRange(0.00f, 0.40f)) * random.NextFloatRange(0.50f, 2.50f),
							color_b = color2.WithColorMult(0.10f),
							glow = 1.00f
						});
					}

					Shake.Emit(ref region, transform.position, random.NextFloatRange(0.00f, 0.20f) * Maths.Clamp((force_len * 0.05f) - 0.01f, 0.00f, 1.00f), 0.25f, 50.00f);
				}
				//else
				//{
				//	light.intensity = 0.00f;
				//}
			}
			//else
			//{
			//	light.intensity = 0.00f;
			//}
		}

		[ISystem.VeryLateUpdate(ISystem.Mode.Single, ISystem.Scope.Region)]
		public static void UpdateSound(ISystem.Info info, Entity entity,
		[Source.Owned] in Levitator.Data levitator, [Source.Owned] ref Levitator.State levitator_state, [Source.Owned] ref Essence.Container.Data container,
		[Source.Owned, Pair.Component<Essence.Container.Data>] ref Sound.Emitter sound_emitter)
		{
			var dir = levitator_state.current_direction;
			//var force_len = levitator_state.current_force * 0.001f * 0.10f;
			var modifier = container.available * container.rate_current * 0.30f;
			//App.WriteLine(modifier);

			sound_emitter.volume_mult = Maths.Lerp2(sound_emitter.volume_mult, Maths.Clamp(modifier * 0.08f, 0.00f, 1.50f), 0.02f, 0.05f);
			sound_emitter.pitch_mult = Maths.Lerp2(sound_emitter.pitch_mult, 0.30f + Maths.Clamp(modifier * 0.10f, 0.40f, 1.00f) * 0.40f, 0.01f, 0.04f);
		}

		public partial struct LevitatorGUI: IGUICommand
		{
			public Entity ent_levitator;
			public Levitator.Data levitator;
			public Levitator.State levitator_state;
			public Transform.Data transform;

			public void Draw()
			{
				using (var window = GUI.Window.Interaction("Levitator"u8, this.ent_levitator))
				{
					this.StoreCurrentWindowTypeID();
					if (window.show)
					{
						ref var region = ref this.ent_levitator.GetRegion();
						var can_edit = this.levitator.flags.HasNone(Data.Flags.No_Editing);
						if (can_edit && this.levitator.flags.HasAny(Data.Flags.Faction))
						{
							can_edit &= Client.GetFactionHandle().CanAccess(this.ent_levitator.GetFactionHandle());
						}

						using (GUI.Disabled.Push(!can_edit))
						{
							for (var i = 0; i < this.levitator.nodes.Length; i++)
							{
								ref var node = ref this.levitator.nodes[i];
								if (node.ratio > Maths.epsilon)
								{
									using (GUI.ID<Levitator.EditRPC, Keyboard.Key>.Push(i))
									using (var group = GUI.Group.New(size: new(GUI.RmX, 48), padding: new(4)))
									{
										GUI.DrawBackground(GUI.tex_panel, group.GetOuterRect(), new(4));

										if (GUI.EnumInput("key"u8, ref node.key, GUI.Rm.SubX(32), show_label: false))
										{
											var rpc = new Levitator.EditRPC();
											rpc.node_edit.index = (byte)i;
											rpc.node_edit.key = node.key;
											rpc.Send(this.ent_levitator);
										}

										GUI.SameLine();

										if (GUI.SliderFloat("modifier"u8, ref node.modifier, min: 0.00f, max: 1.00f, size: GUI.Rm, vertical: true))
										{
											var rpc = new Levitator.EditRPC();
											rpc.node_edit.index = (byte)i;
											rpc.node_edit.modifier = node.modifier;
											rpc.Send(this.ent_levitator);
										}
									}
									if (GUI.IsItemHovered())
									{
										var pos_world = this.transform.LocalToWorld(this.levitator.offset + node.offset);
										var cpos_world = region.WorldToCanvas(pos_world);

										GUI.DrawLine(a: cpos_world, b: region.WorldToCanvas(pos_world + this.transform.LocalToWorldDirection(node.dir * node.ratio * 4)), color: Color32BGRA.Yellow, thickness: 2.00f);
										GUI.DrawCircleFilled(a: cpos_world, radius: region.GetWorldToCanvasScale() * 0.25f, color: Color32BGRA.Yellow, segments: 4);
									}
								}
							}
						}
					}
				}
			}
		}

		[ISystem.EarlyGUI(ISystem.Mode.Single, ISystem.Scope.Region)]
		public static void OnGUI([Source.Owned] in Interactable.Data interactable, Entity entity,
		[Source.Owned] in Levitator.Data levitator, [Source.Owned] in Levitator.State levitator_state, [Source.Owned] in Transform.Data transform)
		{
			if (interactable.IsActive() && levitator.flags.HasNone(Data.Flags.No_GUI))
			{
				var gui = new LevitatorGUI
				{
					ent_levitator = entity,
					levitator = levitator,
					levitator_state = levitator_state,
					transform = transform
				};
				gui.Submit();
			}
		}
#endif
	}
}
