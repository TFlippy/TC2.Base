
namespace TC2.Base.Components
{
	public static partial class Door
	{
		// TODO: add auto-closing
		// TODO: reduce struct size or split it if it's going to be synced often (considering it's a door)
		[IComponent.Data(Net.SendType.Reliable, IComponent.Scope.Region)]
		public partial struct Data(): IComponent
		{
			public static readonly Sound.Handle default_sound_lock = "door_lock";
			public static readonly Sound.Handle default_sound_unlock = "door_unlock";
			public static readonly Sound.Handle default_sound_locked = "door_locked";
			public static readonly Sound.Handle default_sound_stuck = "door.stuck.00";

			public required Sound.Handle sound_open;
			public required Sound.Handle sound_close;

			public Sound.Handle sound_lock = Door.Data.default_sound_lock;
			public Sound.Handle sound_unlock = Door.Data.default_sound_unlock;
			public Sound.Handle sound_locked = Door.Data.default_sound_locked;
			public Sound.Handle sound_stuck = Door.Data.default_sound_stuck;

			public Door.Direction direction;
			public required Door.Flags flags;
			public byte frame_closed = 0;
			public byte frame_open = 4;

			public required Vector2 size_open;
			public required Vector2 size_closed;

			public required Vector2 offset_open;
			public required Vector2 offset_closed;

			public byte fps_close = 10;
			public byte fps_open = 10;
			[Asset.Ignore] public float animation_progress;

			public float autoclose_delay;
			[Asset.Ignore, Net.Ignore, Save.Ignore] public float last_use_time;
		}

		public enum Direction: byte
		{
			Horizontal,
			Vertical
		}

		[Flags]
		public enum Flags: byte
		{
			None = 0,

			Open = 1 << 0,
			Lockable = 1 << 1,
			Locked = 1 << 2,
			Bidirectional = 1 << 3,
			Giant_Only = 1 << 4, // TODO: hack
			Automatic = 1 << 5
		}


#if SERVER
		[ISystem.Event<Map.ImportEvent>(ISystem.Mode.Single, ISystem.Scope.Region)]
		public static void OnImport(ISystem.Info info, Entity entity, ref Region.Data region, [Source.Owned] ref Map.ImportEvent data,
		[Source.Owned] ref Door.Data door)
		{
			//App.WriteLine($"import door {entity}");
			ref var entry = ref data.entry;

			door.flags.AddFlag(Door.Flags.Locked, door.flags.HasAny(Door.Flags.Lockable) && entry.faction != null);
			//door.Sync(entity, true);
		}
#endif

		[Shitcode]
		[ISystem.LateUpdate(ISystem.Mode.Single, ISystem.Scope.Region)]
		public static void UpdateAnimation(ISystem.Info info,
		[Source.Owned] ref Animated.Renderer.Data renderer, [Source.Owned] ref Door.Data door)
		{
			if (door.flags.HasAny(Door.Flags.Open))
			{
				if (door.animation_progress <= 1.00f)
				{
					door.animation_progress = Maths.MoveTowards(door.animation_progress, 1.00f, App.fixed_update_interval_s * door.fps_close);
					renderer.sprite.frame.x = (uint)Maths.LerpInt(door.frame_closed, door.frame_open, door.animation_progress);
				}
			}
			else
			{
				if (door.animation_progress >= 0.00f)
				{
					door.animation_progress = Maths.MoveTowards(door.animation_progress, 0.00f, App.fixed_update_interval_s * door.fps_close);
					renderer.sprite.frame.x = (uint)Maths.LerpInt(door.frame_closed, door.frame_open, door.animation_progress);
				}
			}
		}

		[ISystem.Update.E(ISystem.Mode.Single, ISystem.Scope.Region)]
		public static void OnUpdateBody(ISystem.Info info, Entity ent_door,
		[Source.Owned] ref Door.Data door, [Source.Owned] ref Body.Data body)
		{
			if (door.flags.HasAny(Flags.Locked)) return;

			if (door.flags.HasAny(Door.Flags.Open))
			{
#if SERVER
				if (door.flags.HasAny(Flags.Automatic))
				{
					if ((info.WorldTime - door.last_use_time) >= door.autoclose_delay && door.animation_progress >= 1.00f)
					{
						//App.WriteLine("close");
						door.Close(ent_door, ref body, ref ent_door.GetTrait<Body.Data, Shape.Box>(), ref ent_door.GetTransform(), ref ent_door.GetComponent<Animated.Renderer.Data>());
					}
				}
#endif
			}
			else
			{
#if SERVER
				if (door.flags.HasAny(Flags.Automatic))
				{
					if (body.HasArbiters())
					{
						var h_faction = body.GetFaction();
						foreach (var arbiter in body.GetArbiters())
						{
							var h_faction_arbiter = arbiter.GetFaction();
							if (h_faction_arbiter.IsFriendlyTo(h_faction))
							{
								//App.WriteLine("open");
								door.Open(ent_door, ref body, ref ent_door.GetTrait<Body.Data, Shape.Box>(), ref ent_door.GetTransform(), ref ent_door.GetComponent<Animated.Renderer.Data>());
								door.last_use_time = info.WorldTime;

								break;
							}
						}
					}
				}
#endif
			}
		}

#if SERVER
		[Shitcode]
		public static void Open(ref this Door.Data door, Entity ent_door, ref Body.Data body, ref Shape.Box shape, ref readonly Transform.Data transform, ref Animated.Renderer.Data renderer, Vec2f pos_mouse = default)
		{
			if (door.flags.TryAddFlag(Door.Flags.Open))
			{
				shape.mask.RemoveFlag(Physics.Layer.Solid);
				shape.layer.RemoveFlag(Physics.Layer.Solid);

				var sign = 1.00f;

				if (pos_mouse)
				{
					var delta = (pos_mouse - transform.position);
					if (door.flags.HasAny(Door.Flags.Bidirectional))
					{
						sign = (float)((door.direction == Direction.Horizontal ? delta.X : delta.Y) < Maths.epsilon ? -1.00f : 1.00f);
					}
				}

				var scale = door.direction == Direction.Horizontal ? new Vector2(sign, 1.00f) : new Vector2(1.00f, sign);

				shape.size = door.size_open;
				shape.offset = door.offset_open * scale;

				renderer.scale = scale;
				//renderer.sprite.frame.X = 4;
				renderer.z = -200;

				ref var region = ref ent_door.GetRegion();
				ref var random = ref region.GetRandom();
				Sound.Play(ref region, door.sound_open, transform.position, volume: 0.90f, pitch: random.NextFloatRange(0.95f, 1.05f), priority: 0.40f, dist_multiplier: 0.60f);

				body.MarkDirty();
				door.Sync(ent_door);
				renderer.Sync(ent_door);
				shape.Sync<Shape.Box, Body.Data>(ent_door);
			}
		}

		[Ugly] // TODO: make this include "DOOR STUCK" behavior
		public static void Close(ref this Door.Data door, Entity ent_door, ref Body.Data body, ref Shape.Box shape, ref readonly Transform.Data transform, ref Animated.Renderer.Data renderer)
		{
			if (door.flags.TryRemoveFlag(Door.Flags.Open))
			{
				shape.mask.AddFlag(Physics.Layer.Solid);
				shape.layer.AddFlag(Physics.Layer.Solid);

				shape.size = door.size_closed;
				shape.offset = door.offset_closed;

				//renderer.sprite.frame.X = 0;
				renderer.z = 100.00f;

				ref var region = ref ent_door.GetRegion();
				ref var random = ref region.GetRandom();
				Sound.Play(ref region, door.sound_close, transform.position, volume: 0.90f, pitch: random.NextFloatRange(0.95f, 1.05f), priority: 0.40f, dist_multiplier: 0.60f);

				body.MarkDirty();
				door.Sync(ent_door);
				renderer.Sync(ent_door);
				shape.Sync<Shape.Box, Body.Data>(ent_door);
			}
		}

		[Shitcode]
		[ISystem.Event<Interactable.InteractEvent>(ISystem.Mode.Single, ISystem.Scope.Region)]
		public static void OnInteract(ISystem.Info info, Entity entity, ref XorRandom random, ref Region.Data region, [Source.Owned] ref Interactable.InteractEvent ev,
		[Source.Owned] in Transform.Data transform, [Source.Owned] ref Animated.Renderer.Data renderer,
		[Source.Owned] ref Door.Data door, [Source.Owned] ref Interactable.Data interactable,
		[Source.Owned] ref Body.Data body, [Source.Owned, Pair.Component<Body.Data>] ref Shape.Box shape, [Source.Owned, Optional] in Faction.Data faction)
		{
			var is_same_faction = faction.id == 0 | (ev.faction_id == faction.id);
			//App.WriteValue((is_same_faction, door.flags, ev.faction_id, faction.id, ev.ent_interactor, ev.IsAligned(8)));

			if (is_same_faction && door.flags.HasAny(Door.Flags.Lockable) && ev.control.keyboard.GetKey(Keyboard.Key.LeftShift))
			{
				if (door.flags.HasNone(Door.Flags.Open) && is_same_faction)
				{
					door.flags.ToggleFlag(Door.Flags.Locked); // ^= Door.Flags.Locked;

					if (door.flags.HasAny(Door.Flags.Locked))
					{
						Sound.Play(ref region, door.sound_lock, transform.position, volume: 0.70f, pitch: random.NextFloatRange(0.95f, 1.05f), priority: 0.70f, dist_multiplier: 0.60f);
						WorldNotification.Push(ref region, "* Locks *"u8, 0xffffda00, transform.position);
					}
					else
					{
						Sound.Play(ref region, door.sound_unlock, transform.position, volume: 0.70f, pitch: random.NextFloatRange(0.95f, 1.05f), priority: 0.70f, dist_multiplier: 0.60f);
						WorldNotification.Push(ref region, "* Unlocks *"u8, 0xffffda00, transform.position);
					}

					door.Sync(entity);
				}
			}
			else
			{
				//App.WriteValue((is_same_faction, door.flags, ev.faction_id, faction.id, ev.ent_interactor));

				if (door.flags.HasAll(Door.Flags.Lockable | Door.Flags.Locked) && (!is_same_faction || faction.id == 0))
				{
					Sound.Play(ref region, door.sound_locked, transform.position, volume: 0.70f, pitch: random.NextFloatRange(0.95f, 1.05f), priority: 0.40f, dist_multiplier: 0.60f);
					WorldNotification.Push(ref region, "* Locked *"u8, 0xffff0000, transform.position);
				}
				else
				{
					var stuck = false;
					door.last_use_time = info.WorldTime;

					if (door.flags.HasAny(Door.Flags.Open))
					{
						var mask = shape.GetCombinedMask();
						mask.AddFlag(Physics.Layer.Solid);

						Span<ShapeOverlapResult> results = stackalloc ShapeOverlapResult[8];
						if (region.TryOverlapShapeAll(shape: ref shape,
						hits: ref results,
						mask: mask,
						require: Physics.Layer.Dynamic,
						exclude: Physics.Layer.World | Physics.Layer.Building | Physics.Layer.Door | Physics.Layer.Gas | Physics.Layer.Essence | Physics.Layer.Fire | Physics.Layer.Water | Physics.Layer.Static))
						{
							WorldNotification.Push(ref region, "* DOOR STUCK! *"u8, 0xffff0000, transform.position);
							Sound.Play(ref region, door.sound_stuck, transform.position, volume: 1.00f, pitch: random.NextFloatRange(0.95f, 1.05f), priority: 0.40f, dist_multiplier: 0.75f);
							Shake.Emit(ref region, transform.position, 0.30f, 0.30f, 6.00f);

							foreach (ref var result in results)
							{
								ref var hit_body = ref result.GetBody();
								if (hit_body.IsNotNull())
								{
									var dir = door.offset_open.GetNormalized();
									dir.Y = 1.000f;

									var force = Physics.LimitForce(ref hit_body, dir * -15000.00f, new Vector2(6, 6));

									hit_body.AddForceWorld(force, transform.position);
								}
							}

							stuck = true;
						}
					}
					else
					{
						if (door.flags.HasAny(Door.Flags.Giant_Only) & ev.self_hints.HasNone(NPC.SelfHints.Is_Giant))
						{
							WorldNotification.Push(ref region, "* TOO SMALL! *"u8, 0xffff0000, transform.position);
							Sound.Play(ref region, door.sound_stuck, transform.position, volume: 1.00f, pitch: random.NextFloatExtra(1.25f, 0.35f), priority: 0.32f, dist_multiplier: 0.60f);

							stuck = true;
						}
					}

					if (!stuck)
					{
						var is_open = door.flags.HasAny(Door.Flags.Open);

						if (is_open) door.Close(ent_door: entity, body: ref body, shape: ref shape, transform: in transform, renderer: ref renderer);
						else door.Open(ent_door: entity, body: ref body, shape: ref shape, transform: in transform, renderer: ref renderer, pos_mouse: ev.control.mouse.position);

						//if (door.flags.HasAny(Door.Flags.Open))
						//{
						//	shape.mask.RemoveFlag(Physics.Layer.Solid);
						//	shape.layer.RemoveFlag(Physics.Layer.Solid);

						//	var delta = (ev.control.mouse.position - transform.position);
						//	var sign = 1.00f;

						//	if (door.flags.HasAny(Door.Flags.Bidirectional))
						//	{
						//		sign = (float)((door.direction == Direction.Horizontal ? delta.X : delta.Y) < Maths.epsilon ? -1.00f : 1.00f);
						//	}

						//	var scale = door.direction == Direction.Horizontal ? new Vector2(sign, 1.00f) : new Vector2(1.00f, sign);

						//	shape.size = door.size_open;
						//	shape.offset = door.offset_open * scale;

						//	renderer.scale = scale;
						//	//renderer.sprite.frame.X = 4;
						//	renderer.z = -200;

						//	Sound.Play(ref region, door.sound_open, transform.position, volume: 1.00f, pitch: random.NextFloatRange(0.95f, 1.05f), priority: 0.40f);
						//}
						//else
						//{
						//	shape.mask.AddFlag(Physics.Layer.Solid);
						//	shape.layer.AddFlag(Physics.Layer.Solid);

						//	shape.size = door.size_closed;
						//	shape.offset = door.offset_closed;

						//	//renderer.sprite.frame.X = 0;
						//	renderer.z = 100.00f;

						//	Sound.Play(ref region, door.sound_close, transform.position, volume: 1.00f, pitch: random.NextFloatRange(0.95f, 1.05f), priority: 0.40f);
						//}

						//body.MarkDirty();

						//door.Sync(entity);
						//renderer.Sync(entity);
						//shape.Sync<Shape.Box, Body.Data>(entity);
					}
				}
			}
		}
#endif
	}
}
