namespace LoopedLoaded;

public enum EnemyKind
{
	Chaser,
	Shield,
	Shooter,
	Core,
	Splinter,
	Glimmer,
	Shardguard,
	Lens,
	Blocker
}

public sealed class Enemy : Component
{
	[Property] public ArenaBuilder Arena { get; set; }
	[Property] public GameLoop Loop { get; set; }

	public EnemyKind Kind { get; private set; }
	public bool Alive { get; private set; }
	public bool Bleeding => Time.Now < bleedUntil;
	public int Health { get; private set; }
	public float Radius { get; private set; } = 52f;
	public Vector2 Flat { get; private set; }

	static readonly Color ChaserTint = new Color( 0.95f, 0.28f, 0.22f );
	static readonly Color ShieldTint = new Color( 0.55f, 0.72f, 0.95f );
	static readonly Color ShooterTint = new Color( 1f, 0.55f, 0.18f );
	static readonly Color CoreTint = new Color( 0.78f, 0.18f, 0.32f );
	static readonly Color SplinterTint = new Color( 0.85f, 0.55f, 0.95f );
	static readonly Color GlimmerTint = new Color( 0.62f, 0.95f, 0.9f );
	static readonly Color ShardguardTint = new Color( 0.75f, 0.9f, 1f );
	static readonly Color LensTint = new Color( 0.55f, 0.85f, 0.95f );
	static readonly Color BlockerTint = new Color( 0.2f, 0.35f, 0.95f );
	// Later cubes sit twice as far apart as one dash plus the cube, so a dash from one never reaches the next.
	const float BlockerGapScale = 2f;
	static readonly Color GlassCrackPlate = new Color( 0.94f, 0.98f, 1f );
	static readonly Color HurtTint = new Color( 1f, 0.9f, 0.6f );
	static readonly Color BarBack = new Color( 0.07f, 0.055f, 0.042f );
	static readonly Color BarHigh = new Color( 0.36f, 0.58f, 0.22f );
	static readonly Color BarMid = new Color( 0.86f, 0.64f, 0.2f );
	static readonly Color BarLow = new Color( 0.72f, 0.17f, 0.11f );

	const float BarInset = 3f;
	const int PipLimit = 10;
	const string ShieldModelPath = "models/sheild.vmdl";
	const string ShieldMaterialPath = "materials/sheild/sheild.vmat";
	const string BossShieldModelPath = "models/boss_shield.vmdl";
	const string BossShieldMaterialPath = "materials/boss_shield/boss_shield.vmat";
	const float ShieldHeight = 220f;
	const float ShieldGap = 36f;
	const int PlateHitsToBreak = 2;
	const int PlateBurstDamage = 4;
	const float PlateFlashTime = 0.12f;
	const float PlateShakeAmp = 12f;

	GameObject body;
	GameObject shieldPlate;
	ModelRenderer shieldMesh;
	float shieldReach = 58f;
	float shieldLift = 120f;
	PolyLine outline;
	PolyLine hpBack;
	PolyLine hpFill;
	readonly List<PolyLine> hpPips = new();
	SkinnedModelRenderer hobo;
	EnemyKind builtKind;
	float headTop;
	float barWidth;
	Vector2 moveVelocity;
	Vector2 shove;
	float hitAt = -99f;
	float bleedUntil = -99f;
	float nextBleed;
	bool fromBleed;
	readonly List<(ModelRenderer Renderer, Color Tint)> dressed = new();
	readonly List<Vector3> circle = new( 21 );
	readonly List<Vector3> span = new( 2 );
	float freezeUntil;
	float freezeScale = 1f;
	StunMark stunFx;
	float shotAt = -99f;
	float telegraphUntil;
	float attackUntil;
	float attackReadyAt;
	int plateHits;
	bool plateBroken;
	bool bossPlate;
	ShieldBreak plateCut;
	float plateHitAt = -99f;
	Vector2 shootFlank;
	float flankUntil;

	// Blocker: the lane mark it is walking to, and the furthest mark it has already claimed.
	// LastMark only moves forward, so a destroyed cube is never refilled behind it.
	bool planned;
	bool settled;
	bool holding;
	float holdSign;
	bool hasLastMark;
	float plantMark;
	float lastMark;
	PathBlock planted;
	Vector2 lastImpulse = Vector2.Right;
	readonly EnemyDrive drive = new();
	int markSlot;
	int ringSegments;
	int markDetail = -1;

	bool Melee => Kind is EnemyKind.Chaser or EnemyKind.Splinter or EnemyKind.Glimmer
		or EnemyKind.Shield or EnemyKind.Shardguard;

	public Color LiveTint => Kind switch
	{
		EnemyKind.Shield => ShieldTint,
		EnemyKind.Shooter => ShooterTint,
		EnemyKind.Core => CoreTint,
		EnemyKind.Splinter => SplinterTint,
		EnemyKind.Glimmer => GlimmerTint,
		EnemyKind.Shardguard => ShardguardTint,
		EnemyKind.Lens => LensTint,
		EnemyKind.Blocker => BlockerTint,
		_ => ChaserTint
	};

	public bool Frozen => Time.Now < freezeUntil;
	public float SlowScale => Frozen ? freezeScale : 1f;
	public int MaxHealth { get; private set; }

	public void UseBossShield()
	{
		bossPlate = true;
	}

	public void Setup( EnemyKind kind, Vector2 flat, int health )
	{
		Kind = kind;
		Flat = flat;
		Health = health;
		MaxHealth = health;
		Alive = true;
		freezeUntil = 0f;
		freezeScale = 1f;
		if ( stunFx.IsValid() )
		{
			stunFx.GameObject.Destroy();
			stunFx = null;
		}
		markUntil = 0f;
		shotAt = Time.Now + Game.Random.Float( 0.12f, 0.45f );
		telegraphUntil = 0f;
		attackUntil = 0f;
		attackReadyAt = 0f;
		plateHits = 0;
		plateBroken = false;
		plateHitAt = -99f;
		shootFlank = Vector2.Zero;
		flankUntil = 0f;
		planned = false;
		settled = false;
		holding = false;
		holdSign = 1f;
		hasLastMark = false;
		plantMark = 0f;
		lastMark = 0f;
		planted = null;
		Radius = kind switch
		{
			EnemyKind.Core => Arena.IsValid() ? Arena.Geometry.CoreRadius : 230f,
			EnemyKind.Lens => GameSettings.Boss.LensRadius,
			_ => GameSettings.Enemies.RadiusOf( kind )
		};

		if ( Arena.IsValid() && Kind != EnemyKind.Core && Kind != EnemyKind.Lens )
		{
			var pos = Flat;
			Arena.Geometry.Eject( ref pos, Radius, true, pos );
			Flat = pos;
			Separate();
		}

		var toPlayer = Loop.IsValid() && Loop.Runner.IsValid() ? Loop.Runner.Flat - Flat : -Flat;
		drive.Reset( toPlayer );
		moveVelocity = Vector2.Zero;
		shove = Vector2.Zero;
		lastImpulse = Vector2.Right;
		markSlot = Loop.IsValid() ? Loop.Enemies.Count : 0;
		ringSegments = 0;
		markDetail = -1;
		WorldPosition = new Vector3( Flat.x, Flat.y, 0f );
		RebuildVisuals();

		if ( body.IsValid() )
			body.Enabled = true;
	}

	public bool Marked => Time.Now < markUntil;

	float markUntil;

	public bool BlocksDamage( Vector2 incoming, RoundProjectile source ) => BlocksFrom( incoming, source );

	public bool BlocksFrom( Vector2 incoming, RoundProjectile source, bool asBounce = false, Vector2 from = default, bool ignorePlate = false )
	{
		if ( Kind == EnemyKind.Core )
			return !asBounce && (source is null || source.Ricochets <= 0);

		if ( Kind == EnemyKind.Lens )
			return false;

		if ( Kind != EnemyKind.Shield && Kind != EnemyKind.Shardguard )
			return false;

		if ( ignorePlate )
			return false;

		if ( !Loop.IsValid() || !Loop.Runner.IsValid() )
			return false;

		var facing = ShieldFacing;
		if ( ArenaGeometry.Dot( incoming, facing ) >= -0.22f )
			return false;

		return !plateBroken;
	}

	public bool SoakPlate( int damage, Vector3 at = default, Vector2 normal = default )
	{
		if ( plateBroken || (Kind != EnemyKind.Shield && Kind != EnemyKind.Shardguard) )
			return false;

		if ( damage <= 0 )
			return true;

		plateHits++;
		plateHitAt = Time.Now;
		if ( at == default )
			at = shieldPlate.IsValid() ? shieldPlate.WorldPosition : WorldPosition;
		if ( normal.Length <= 0.01f )
			normal = Vector2.Right;

		var breaking = plateHits >= PlateHitsToBreak || damage >= PlateBurstDamage;
		if ( !breaking )
		{
			ImpactFlash.Spawn( Scene, at, Color.White, 0.7f );
			WallSparks.Spawn( Scene, at, normal, new Color( 1f, 0.78f, 0.42f ) );
			plateCut?.Flake( Scene, normal, 1 );
			ArenaSounds.Hit( at );
			return true;
		}

		plateBroken = true;
		ImpactFlash.Spawn( Scene, at, Color.White, 1.2f );
		WallSparks.Spawn( Scene, at, normal, new Color( 1f, 0.86f, 0.55f ) );
		plateCut?.Flake( Scene, normal, 3 );
		ArenaSounds.Crack( at );
		return true;
	}

	void DropPlate()
	{
		var plate = shieldPlate;
		shieldPlate = null;
		shieldMesh = null;
		plateCut = null;
		if ( !plate.IsValid() )
			return;

		plate.Enabled = false;
		plate.Destroy();
	}

	public void Mark( float duration )
	{
		if ( Locations.IsBoss( Kind ) || duration <= 0f )
			return;

		markUntil = MathF.Max( markUntil, Time.Now + duration );
	}

	public void Stun( float duration )
	{
		if ( !Alive || Locations.IsBoss( Kind ) || duration <= 0.01f )
			return;

		freezeUntil = MathF.Max( freezeUntil, Time.Now + duration );
		freezeScale = MathF.Min( freezeScale, 0.3f );
		shotAt = MathF.Max( shotAt, Time.Now + duration );
		telegraphUntil = 0f;
		attackUntil = MathF.Max( attackUntil, Time.Now + duration );

		var crown = headTop > 1f ? headTop - 36f : 150f;
		if ( !stunFx.IsValid() )
			stunFx = StunMark.Spawn( this, crown );

		stunFx.Arm( duration );
	}

	const float ShoveDrag = 6f;
	const float ShoveStop = 16f;
	const float ShoveCap = 2400f;

	bool Sliding => shove.Length >= ShoveStop;

	public void Shove( Vector2 delta )
	{
		if ( !Alive || Locations.IsBoss( Kind ) || delta.Length < 0.01f )
			return;

		shove += delta * ShoveDrag;
		var cap = ShoveCap * ShoveDrag;
		if ( shove.Length > cap )
			shove = shove.Normal * cap;

		lastImpulse = delta.Normal;
	}

	void SlideShove()
	{
		if ( !Sliding || !Arena.IsValid() )
		{
			shove = Vector2.Zero;
			return;
		}

		var dt = Time.Delta;
		if ( dt <= 0.0001f )
			return;

		var pos = Flat;
		Arena.Geometry.MoveBody( ref pos, shove * dt, Radius, true );
		var length = pos.Length;
		var inner = Arena.Geometry.CoreRadius + GameSettings.Enemies.ShoveInnerPad;
		var track = Arena.Geometry.TrackRadius - GameSettings.Enemies.TrackPad;
		if ( length < 1f )
			pos = Vector2.Right * inner;
		else if ( length < inner )
			pos = pos.Normal * inner;
		else if ( length > track )
			pos = pos.Normal * track;

		Flat = pos;
		shove *= MathF.Exp( -ShoveDrag * dt );
	}

	public void Damage( int amount, float freezeDuration, float freezeScale )
	{
		if ( freezeDuration > 0f )
		{
			freezeUntil = MathF.Max( freezeUntil, Time.Now + freezeDuration );
			this.freezeScale = MathF.Min( this.freezeScale, freezeScale <= 0.01f ? 1f : freezeScale );
		}

		Damage( amount, null );
	}

	public void Damage( int amount, RoundProjectile source )
	{
		if ( !Alive )
			return;

		Health -= amount;
		hitAt = Time.Now;

		if ( source is not null )
		{
			var away = Flat - source.Flat;
			if ( away.Length > 1f )
				lastImpulse = away.Normal;
		}
		else if ( Loop.IsValid() && Loop.Runner.IsValid() )
		{
			var away = Flat - Loop.Runner.Flat;
			if ( away.Length > 1f )
				lastImpulse = away.Normal;
		}

		if ( source is not null && source.Flight.FreezeDuration > 0f )
		{
			freezeUntil = MathF.Max( freezeUntil, Time.Now + source.Flight.FreezeDuration );
			freezeScale = MathF.Min( freezeScale, source.Flight.FreezeScale );
		}

		var world = Arena.Geometry.ToPlayWorld( Flat );
		ArenaSounds.Hit();

		if ( Health <= 0 )
		{
			Die();
			return;
		}

		if ( amount > 0 && !fromBleed )
			RefreshBleed();

		ArenaSounds.Flesh( world );
		ImpactFlash.Spawn( Scene, world, HurtTint, 1.1f );
	}

	void RefreshBleed()
	{
		if ( !Loop.IsValid() || !Loop.Inventory.IsValid() || Loop.Inventory.Loadout is null )
			return;

		var level = Loop.Inventory.Loadout.TraitLevel( Trinkets.Find( "PIN" ) );
		if ( level <= 0 )
			return;

		var seconds = level switch
		{
			>= 3 => 8f,
			2 => 5f,
			_ => 3f
		};
		var fresh = Time.Now >= bleedUntil;
		bleedUntil = Time.Now + seconds;
		if ( fresh || nextBleed <= Time.Now )
			nextBleed = Time.Now + 1f;
	}

	void TickBleed()
	{
		if ( Time.Now >= bleedUntil || Time.Now < nextBleed )
			return;

		nextBleed = Time.Now + 1f;
		fromBleed = true;
		Damage( 1, null );
		fromBleed = false;
	}

	void Die()
	{
		Alive = false;

		// Cubes already planted outlive their owner; a cube not yet planted is simply never made.
		if ( Loop.IsValid() )
		{
			foreach ( var block in Loop.PathBlocks )
			{
				if ( block.IsValid() && block.Owner == this )
					block.Owner = null;
			}
		}

		planted = null;
		planned = false;
		holding = false;
		if ( stunFx.IsValid() )
		{
			stunFx.GameObject.Destroy();
			stunFx = null;
		}

		GibChunk.Burst( Loop, Scene, hobo, WorldPosition, lastImpulse, LiveTint, Radius );

		if ( body.IsValid() )
			body.Enabled = false;

		outline?.Clear();
		ClearBar();
		shieldPlate?.Destroy();

		var world = Arena.Geometry.ToPlayWorld( Flat );
		ArenaSounds.Explode( world );
		ImpactFlash.Spawn( Scene, world, LiveTint, Locations.IsBoss( Kind ) ? 4.5f : 2.2f );

		if ( !Loop.IsValid() )
		{
			GameObject.Destroy();
			return;
		}

		Loop.Retire( this );

		if ( Locations.IsBoss( Kind ) )
			Loop.BeatBoss();
		else
			Loop.RegisterKill( Kind, Flat );
	}

	Vector2 LookFlat
	{
		get
		{
			if ( Kind == EnemyKind.Core || Kind == EnemyKind.Lens )
				return ArenaGeometry.FromAngle( Time.Now * 0.35f );

			if ( Kind == EnemyKind.Shield || Kind == EnemyKind.Shardguard )
				return ShieldFacing;

			if ( moveVelocity.Length > 12f )
				return drive.Look;

			if ( Loop.IsValid() && Loop.Runner.IsValid() )
			{
				var to = Loop.Runner.Flat - Flat;
				if ( to.Length > 1f )
					return to.Normal;
			}

			return new Vector2( -1f, 0f );
		}
	}

	void PaintDressed( float flash, bool frozen )
	{
		if ( !body.IsValid() )
			return;

		if ( dressed.Count == 0 )
		{
			foreach ( var renderer in body.GetComponentsInChildren<ModelRenderer>( true ) )
				dressed.Add( (renderer, renderer.Tint) );
		}

		var overlay = HurtTint;
		var blend = flash;
		if ( frozen )
		{
			overlay = new Color( 0.45f, 0.9f, 1f );
			blend = MathF.Max( blend, 0.55f );
		}

		if ( stunFx.IsValid() )
		{
			var pulse = 0.5f + 0.5f * MathF.Sin( Time.Now * 34f );
			overlay = new Color( 1f, 0.78f, 0.18f );
			blend = MathF.Max( blend, 0.62f + 0.3f * pulse );
		}

		if ( Kind == EnemyKind.Shooter && telegraphUntil > Time.Now )
		{
			overlay = Color.White;
			blend = MathF.Max( blend, 0.45f );
		}

		foreach ( var mesh in dressed )
		{
			if ( !mesh.Renderer.IsValid() )
				continue;

			Blocks.NoEnemyShadow( mesh.Renderer );
			mesh.Renderer.Tint = Color.Lerp( mesh.Tint, overlay, blend );
			if ( Bleeding )
				mesh.Renderer.Tint = Color.Lerp( mesh.Renderer.Tint, new Color( 0.42f, 0.02f, 0.05f ), 0.55f );
		}
	}

	Vector2 ShieldFacing
	{
		get
		{
			if ( Loop.IsValid() && Loop.Runner.IsValid() )
			{
				var toPlayer = Loop.Runner.Flat - Flat;
				if ( toPlayer.Length > 1f )
					return toPlayer.Normal;
			}

			return Flat.Length > 1f ? Flat.Normal : Vector2.Up;
		}
	}

	protected override void OnUpdate()
	{
		if ( !Arena.IsValid() || !Alive )
			return;

		if ( Loop.IsValid() && Loop.IsFrozen )
		{
			Paint();
			return;
		}

		Move();
		ThinkShoot();
		ThinkMelee();
		TickBleed();
		if ( !Alive )
			return;

		Paint();
	}

	public void ShiftTime( float dt )
	{
		hitAt += dt;
		shotAt += dt;
		if ( freezeUntil > 0f )
			freezeUntil += dt;
		if ( stunFx.IsValid() )
			stunFx.Shift( dt );
		if ( telegraphUntil > 0f )
			telegraphUntil += dt;
		if ( attackUntil > 0f )
			attackUntil += dt;
		if ( attackReadyAt > 0f )
			attackReadyAt += dt;
		if ( bleedUntil > 0f )
			bleedUntil += dt;
		if ( nextBleed > 0f )
			nextBleed += dt;
		if ( flankUntil > 0f )
			flankUntil += dt;

		drive.Shift( dt );
	}

	float Pressure => Loop.IsValid() ? Loop.Threat : 1f;

	void Move()
	{
		if ( !Loop.IsValid() || !Loop.Runner.IsValid() )
			return;

		var frozen = Time.Now < freezeUntil;
		var scale = frozen ? freezeScale : 1f;
		var cfg = GameSettings.Enemies;
		var inner = Arena.Geometry.CoreRadius + cfg.InnerPad;
		var track = Arena.Geometry.TrackRadius - cfg.TrackPad;

		if ( !Sliding )
		{
			switch ( Kind )
			{
				case EnemyKind.Core:
				case EnemyKind.Lens:
					break;
				case EnemyKind.Chaser:
				case EnemyKind.Splinter:
				{
					var stats = cfg.Of( Kind );
					var lead = Loop.Runner.Tangent * (stats.Lead + stats.LeadPressure * Pressure);
					Seek( Loop.Runner.Flat + lead, stats.SeekSpeed * Pressure * scale, inner, track );
					break;
				}
				case EnemyKind.Glimmer:
				{
					var stats = cfg.Of( Kind );
					var lead = Loop.Runner.Tangent * (stats.Lead + stats.LeadPressure * Pressure);
					Seek( Loop.Runner.Flat + lead, stats.SeekSpeed * Pressure * scale, inner, track );
					break;
				}
				case EnemyKind.Shield:
				case EnemyKind.Shardguard:
				{
					var stats = cfg.Of( Kind );
					Seek( Loop.Runner.Flat, stats.SeekSpeed * Pressure * scale, inner, Arena.Geometry.TrackRadius + cfg.ShieldTrackExtra );
					break;
				}
				case EnemyKind.Shooter:
					MoveShooter( scale, inner );
					break;
				case EnemyKind.Blocker:
					MoveBlocker( scale, inner, track );
					break;
			}
		}

		Separate();
		SlideShove();
		moveVelocity = Sliding ? shove : drive.Velocity + shove;
		WorldPosition = new Vector3( Flat.x, Flat.y, 0f );
	}

	void Seek( Vector2 goal, float speed, float minRadius, float maxRadius )
	{
		Flat = drive.Step( Arena.Geometry, Flat, goal, Radius, speed, minRadius, maxRadius, Loop.Enemies.Count );
	}

	void Separate()
	{
		if ( Locations.IsBoss( Kind ) || !Loop.IsValid() || !Arena.IsValid() )
			return;

		var nudges = 0;
		foreach ( var other in Loop.Enemies )
		{
			if ( other == this || !other.IsValid() || !other.Alive || Locations.IsBoss( other.Kind ) )
				continue;

			var gap = Flat - other.Flat;
			var reach = Radius + other.Radius;
			var dist = gap.Length;
			if ( dist >= reach )
				continue;

			var away = dist > 0.5f
				? gap / dist
				: Flat.Length > 1f ? new Vector2( -Flat.y, Flat.x ).Normal : Vector2.Right;
			var overlap = reach - dist;
			var moved = Nudge( away * (overlap * 0.5f) );
			other.Nudge( -away * MathF.Max( 0f, overlap - moved ) );
			if ( ++nudges >= 4 )
				return;
		}
	}

	float Nudge( Vector2 delta )
	{
		if ( Sliding )
			return 0f;

		var length = delta.Length;
		if ( length < 0.01f || !Arena.IsValid() )
			return 0f;

		var from = Flat;
		var pos = from;
		Arena.Geometry.MoveBody( ref pos, delta, Radius, true );

		var cfg = GameSettings.Enemies;
		var min = MathF.Min( Arena.Geometry.CoreRadius + cfg.InnerPad, from.Length );
		var max = MathF.Max( Arena.Geometry.TrackRadius - cfg.TrackPad, from.Length );
		var span = pos.Length;
		if ( span > 1f && (span < min || span > max) )
			pos = pos.Normal * Math.Clamp( span, min, max );

		Flat = pos;
		WorldPosition = new Vector3( Flat.x, Flat.y, 0f );
		return MathF.Max( 0f, ArenaGeometry.Dot( pos - from, delta / length ) );
	}

	void MoveShooter( float scale, float inner )
	{
		var geo = Arena.Geometry;
		var gun = GameSettings.Enemies.Shooter;
		var speed = gun.Speed * MathF.Max( gun.SpeedPressureFloor, Pressure ) * scale;
		var band = MathX.Lerp( inner + gun.BandInnerPad, geo.TrackInner - gun.BandOuterPad, gun.BandMix );

		if ( TrackFlank( geo, Loop.Runner.Flat ) )
		{
			Seek( shootFlank, speed, geo.CoreRadius + gun.FlankInnerPad, geo.TrackInner - gun.FlankOuterPad );
			return;
		}

		var ahead = ArenaGeometry.ToAngle( Flat ) - gun.Orbit * Pressure * scale;
		Seek( ArenaGeometry.FromAngle( ahead ) * band, speed, inner, geo.TrackInner - gun.OrbitOuterPad );
	}

	bool TrackFlank( ArenaGeometry geo, Vector2 player )
	{
		if ( !geo.SightBlocked( Flat, player, out var hit ) )
		{
			flankUntil = 0f;
			return false;
		}

		var held = flankUntil > 0f;
		var arrived = held && (shootFlank - Flat).Length < Radius + 20f;
		if ( held && !arrived && Time.Now < flankUntil )
			return true;

		geo.WallEnds( hit, Radius, out var a, out var b );

		if ( held && (arrived || drive.Squeezed) )
		{
			shootFlank = (a - shootFlank).Length >= (b - shootFlank).Length ? a : b;
			drive.FlipSide( Flat );
		}
		else
			shootFlank = OpenEnd( geo, player, a, b );

		flankUntil = Time.Now + GameSettings.Enemies.Shooter.FlankHold;
		return true;
	}

	Vector2 OpenEnd( ArenaGeometry geo, Vector2 player, Vector2 a, Vector2 b )
	{
		var near = (a - Flat).Length <= (b - Flat).Length ? a : b;
		var far = near == a ? b : a;
		var nearSees = !geo.SightBlocked( near, player, out _ );
		var farSees = !geo.SightBlocked( far, player, out _ );

		if ( nearSees != farSees )
			return nearSees ? near : far;

		return near;
	}

	// Blocker: never chases. It walks to a mark on the lap the runner has not covered, plants a block on the lane,
	// then immediately takes the next mark further clockwise. When nothing fits before the finish, it keeps
	// walking on the far side of the disk, away from the runner. Contact only happens when the player drives into it.
	void MoveBlocker( float scale, float inner, float track )
	{
		var runner = Loop.Runner;
		var geo = Arena.Geometry;
		var plant = GameSettings.Enemies.Plant;
		var speed = MathF.Max( 20f, GameSettings.Enemies.Of( Kind ).SeekSpeed * Pressure * scale );
		var reach = runner.PlayerRadius;
		var standRadius = Math.Clamp( geo.TrackRadius - plant.HoldDistance, inner, track );

		if ( planned && Overran( runner, plant, reach ) )
			planned = false;

		if ( !planned && !holding )
		{
			planned = TryPlan( runner, geo, plant, reach, inner, track );
			// Before the first cube, walk out to the approach ring and try again.
			// After a cube, or once this lap has no mark left, hold.
			if ( !planned && (hasLastMark || !RoomAhead( runner, plant, reach ) || AtRadius( standRadius )) )
				BeginHold();
		}

		if ( planned )
		{
			settled = false;
			var goal = ApproachAt( runner, plantMark, standRadius );
			Seek( goal, speed, inner, track );
			if ( (Flat - goal).Length <= plant.ArriveReach )
				PlaceOrRetarget( runner, geo, plant, speed, reach, inner, track, standRadius );
		}

		if ( holding )
			KeepAway( runner, Math.Clamp( standRadius - plant.RetreatDistance, inner, track ), speed, inner, track );
		else if ( !planned )
			Rest( standRadius, speed, inner, track );

		KeepClear( runner, plant );
	}

	bool Overran( RingRunner runner, BlockerStats plant, float reach )
		=> plantMark - PathBlock.Along * 0.5f - reach - runner.TravelledArc < plant.MinAhead;

	void BeginHold()
	{
		if ( !holding && Loop.Runner.IsValid() )
		{
			var away = ArenaGeometry.ToAngle( Loop.Runner.Flat ) + MathF.PI;
			holdSign = WrapAngle( away - ArenaGeometry.ToAngle( Flat ) ) >= 0f ? 1f : -1f;
		}

		holding = true;
		planned = false;
		settled = false;
	}

	// After the last cube, stay on the inner ring opposite the runner and keep walking.
	// The goal stays a step ahead, so he never arrives and freezes.
	void KeepAway( RingRunner runner, float radius, float speed, float inner, float track )
	{
		var mine = ArenaGeometry.ToAngle( Flat );
		var away = ArenaGeometry.ToAngle( runner.Flat ) + MathF.PI;
		var delta = WrapAngle( away - mine );
		var step = MathF.Abs( delta ) > 0.5f ? delta : holdSign * 0.7f;
		Seek( ArenaGeometry.FromAngle( mine + step ) * radius, speed * 0.55f, inner, track );
	}

	static float WrapAngle( float radians )
		=> radians - MathF.Tau * MathF.Floor( (radians + MathF.PI) / MathF.Tau );

	void Claim( float mark )
	{
		if ( hasLastMark && mark <= lastMark )
			return;

		lastMark = mark;
		hasLastMark = true;
	}

	static Vector2 ApproachAt( RingRunner runner, float mark, float standRadius )
		=> ArenaGeometry.FromAngle( PathBlock.AngleAt( runner, mark ) ) * standRadius;

	bool AtRadius( float radius )
	{
		var rest = (Flat.Length > 1f ? Flat.Normal : Vector2.Right) * radius;
		return (Flat - rest).Length <= 24f;
	}

	// True while some mark before the lap finish is still past the player and past LastMark.
	bool RoomAhead( RingRunner runner, BlockerStats plant, float reach )
	{
		var half = PathBlock.Along * 0.5f;
		var finish = runner.Lap * MathF.Tau * runner.Radius;
		var hi = finish - half - 20f;
		var ahead = runner.TravelledArc + half + reach + plant.MinAhead;
		var floor = hasLastMark ? MathF.Max( ahead, lastMark + PlantGap( runner ) ) : ahead;
		return hi > floor;
	}

	static float PlantGap( RingRunner runner )
		=> BlockerGapScale * (runner.DashDistance + PathBlock.Along);

	// Plant only if the mark is still ahead and clear. Otherwise take the next clockwise mark, or hold.
	void PlaceOrRetarget( RingRunner runner, ArenaGeometry geo, BlockerStats plant, float speed, float reach, float inner, float track, float standRadius )
	{
		if ( Overran( runner, plant, reach ) || !PlantSpacingOk( runner, plantMark, reach ) )
		{
			planned = TryPlan( runner, geo, plant, reach, inner, track );
			if ( !planned )
				BeginHold();
			else
				Seek( ApproachAt( runner, plantMark, standRadius ), speed, inner, track );

			return;
		}

		var block = PathBlock.Spawn( Loop, plantMark, this );
		if ( !block.IsValid() )
			return;

		planted = block;
		Claim( plantMark );
		planned = TryPlan( runner, geo, plant, reach, inner, track );
		if ( !planned )
			BeginHold();
		else
			Seek( ApproachAt( runner, plantMark, standRadius ), speed, inner, track );
	}

	void Rest( float radius, float speed, float inner, float track )
	{
		var rest = (Flat.Length > 1f ? Flat.Normal : Vector2.Right) * radius;
		var off = (Flat - rest).Length;
		if ( settled && off > 60f )
			settled = false;
		else if ( !settled && off <= 24f )
			settled = true;

		if ( settled )
			drive.Halt();
		else
			Seek( rest, speed, inner, track );
	}

	bool TryPlan( RingRunner runner, ArenaGeometry geo, BlockerStats plant, float reach, float inner, float track )
	{
		var half = PathBlock.Along * 0.5f;
		var now = runner.TravelledArc;
		var lapLength = MathF.Tau * runner.Radius;
		var finish = runner.Lap * lapLength;
		var hi = finish - half - 20f;
		var ahead = now + half + reach + plant.MinAhead;
		var gap = PlantGap( runner );
		float floor;
		if ( hasLastMark )
			floor = MathF.Max( ahead, lastMark + gap );
		else
		{
			// Opening cube: the first third of this lap, or the middle if that third is already behind the runner.
			var lapStart = finish - lapLength;
			var third = lapStart + lapLength / 3f;
			var middle = lapStart + lapLength * 0.5f;
			if ( third >= ahead )
				floor = third;
			else if ( middle >= ahead )
				floor = middle;
			else
			{
				// Both early slots are already behind the runner. Step forward by whole gaps
				// from the middle, instead of chasing a point that keeps sliding to the finish.
				floor = middle + gap;
				while ( floor < ahead && floor + gap <= hi )
					floor += gap;
			}
		}

		if ( floor < ahead || hi <= floor )
			return false;

		var standRadius = Math.Clamp( geo.TrackRadius - plant.HoldDistance, inner, track );
		return SearchMark( runner, geo, standRadius, reach, floor, hi, gap );
	}

	// Take the first open mark at or after floor. Do not shove it to the end of the lap.
	bool SearchMark( RingRunner runner, ArenaGeometry geo, float standRadius, float reach, float floor, float hi, float gap )
	{
		var mark = floor;
		for ( var step = 0; step < 80 && mark <= hi; step++ )
		{
			var spaced = SpaceMark( runner, mark, gap, reach );
			if ( spaced > hi )
				return false;

			if ( spaced > mark + 0.5f )
			{
				mark = spaced;
				continue;
			}

			if ( SpotOpen( geo, runner, mark, standRadius ) )
			{
				plantMark = mark;
				return true;
			}

			mark += MathF.Max( PathBlock.Along, 80f );
		}

		return false;
	}

	// Slide forward off any cube or planned mark that a dash from here would still reach.
	float SpaceMark( RingRunner runner, float mark, float gap, float reach )
	{
		for ( var guard = 0; guard < 8; guard++ )
		{
			var next = mark;
			foreach ( var block in Loop.PathBlocks )
			{
				if ( !block.IsValid() || block.FarEdge( reach ) <= runner.TravelledArc )
					continue;

				if ( MathF.Abs( next - block.TravelMark ) < gap )
					next = MathF.Max( next, block.TravelMark + gap );
			}

			foreach ( var other in Loop.Enemies )
			{
				if ( other == this || !other.IsValid() || !other.Alive || other.Kind != EnemyKind.Blocker || !other.planned )
					continue;

				if ( MathF.Abs( next - other.plantMark ) < gap )
					next = MathF.Max( next, other.plantMark + gap );
			}

			if ( hasLastMark && next < lastMark + gap )
				next = lastMark + gap;

			if ( next <= mark + 0.01f )
				return mark;

			mark = next;
		}

		return mark;
	}

	bool SpotOpen( ArenaGeometry geo, RingRunner runner, float mark, float standRadius )
	{
		var angle = PathBlock.AngleAt( runner, mark );
		var stand = ArenaGeometry.FromAngle( angle ) * standRadius;
		var lanePoint = geo.TrackPoint( angle );
		var cube = lanePoint;
		geo.Eject( ref cube, PathBlock.Across * 0.5f, true, lanePoint );
		var spot = stand;
		geo.Eject( ref spot, Radius, true, stand );
		return (cube - lanePoint).Length <= 6f && (spot - stand).Length <= 6f;
	}

	// Obstacles ahead of the runner sit at least two dashes apart, so a dash from one never lands on the next.
	bool PlantSpacingOk( RingRunner runner, float mark, float reach )
	{
		var gap = PlantGap( runner );
		if ( hasLastMark && mark < lastMark + gap )
			return false;

		foreach ( var block in Loop.PathBlocks )
		{
			if ( !block.IsValid() || block.FarEdge( reach ) <= runner.TravelledArc )
				continue;

			if ( MathF.Abs( mark - block.TravelMark ) < gap )
				return false;
		}

		foreach ( var other in Loop.Enemies )
		{
			if ( other == this || !other.IsValid() || !other.Alive || other.Kind != EnemyKind.Blocker || !other.planned )
				continue;

			if ( MathF.Abs( mark - other.plantMark ) < gap )
				return false;
		}

		return true;
	}

	// Never step into the standoff bubble around the runner.
	void KeepClear( RingRunner runner, BlockerStats plant )
	{
		var bubble = plant.HoldDistance * 0.9f;
		var gap = Flat - runner.Flat;
		var dist = gap.Length;
		if ( dist >= bubble )
			return;

		var away = dist > 1f ? gap / dist : (Flat.Length > 1f ? Flat.Normal : Vector2.Right);
		Nudge( away * (bubble - dist) );
	}

	void ThinkShoot()
	{
		if ( Kind != EnemyKind.Shooter || !Loop.IsValid() || !Loop.Runner.IsValid() )
			return;

		var gun = GameSettings.Enemies.Shooter;
		var interval = MathF.Max( gun.IntervalFloor, gun.Interval / Pressure );
		var telegraph = MathF.Max( gun.TelegraphFloor, gun.Telegraph / MathF.Sqrt( Pressure ) );
		var clear = !Arena.Geometry.SightBlocked( Flat, LeadPoint(), out _ );

		if ( Time.Now < telegraphUntil )
			return;

		if ( Time.Now >= shotAt && telegraphUntil <= 0f )
		{
			if ( !clear )
				return;

			telegraphUntil = Time.Now + telegraph;
			return;
		}

		if ( telegraphUntil > 0f && Time.Now >= telegraphUntil )
		{
			telegraphUntil = 0f;
			if ( !clear )
			{
				shotAt = Time.Now;
				return;
			}

			shotAt = Time.Now + interval;
			EnemyShot.Fire( Loop, Flat, LeadDirection(), GameSettings.Enemies.Shooter.ShotSpeed );
			attackUntil = Time.Now + HoboLook.PlayShoot( hobo );
		}
	}

	void ThinkMelee()
	{
		if ( !Melee || !hobo.IsValid() || !hobo.Active || !Loop.IsValid() || !Loop.Runner.IsValid() )
			return;

		if ( Time.Now < freezeUntil || Time.Now < attackUntil || Time.Now < attackReadyAt )
			return;

		var reach = Radius + Loop.Runner.PlayerRadius + GameSettings.Enemies.MeleeReachPad;
		if ( (Loop.Runner.Flat - Flat).Length > reach )
			return;

		attackUntil = Time.Now + HoboLook.PlayAttack( hobo );
		attackReadyAt = attackUntil + 0.22f;
	}

	Vector2 LeadPoint()
	{
		var runner = Loop.Runner;
		var to = runner.Flat - Flat;
		var gun = GameSettings.Enemies.Shooter;
		var dist = MathF.Max( gun.LeadMinDistance, to.Length );
		var travel = dist / gun.ShotSpeed;
		return runner.Flat + runner.Tangent * (runner.Speed * travel);
	}

	Vector2 LeadDirection()
	{
		var to = Loop.Runner.Flat - Flat;
		var lead = LeadPoint() - Flat;
		return lead.Length > 1f ? lead.Normal : to.Normal;
	}

	void Paint()
	{
		if ( !Alive )
			return;

		RebuildVisuals();

		var flash = MathF.Max( 0f, 1f - (Time.Now - hitAt) * 6f );
		var frozen = Time.Now < freezeUntil;
		var tint = Color.Lerp( LiveTint, HurtTint, flash );

		if ( frozen )
			tint = Color.Lerp( tint, new Color( 0.45f, 0.9f, 1f ), 0.55f );

		if ( stunFx.IsValid() )
			tint = Color.Lerp( tint, new Color( 1f, 0.82f, 0.22f ), 0.42f + 0.28f * (0.5f + 0.5f * MathF.Sin( Time.Now * 34f )) );

		if ( Kind == EnemyKind.Shooter && telegraphUntil > Time.Now )
			tint = Color.Lerp( tint, Color.White, 0.45f );

		var cloaked = Kind == EnemyKind.Glimmer && !RoundNear();
		if ( body.IsValid() )
			body.Enabled = !cloaked;

		if ( cloaked )
		{
			outline?.Clear();
			ClearBar();
			if ( shieldPlate.IsValid() )
				shieldPlate.Enabled = false;
			return;
		}

		var look = LookFlat;
		if ( look.Length > 0.1f && body.IsValid() )
		{
			var facing = Blocks.FlatFacing( look );
			if ( Kind == EnemyKind.Lens )
				facing *= LensLook.FaceYaw;
			body.WorldRotation = Ease( body.WorldRotation, facing, 13f );
		}

		if ( hobo.IsValid() && Kind == EnemyKind.Lens )
			LensLook.PlayIdle( hobo );
		else if ( hobo.IsValid() )
		{
			var pace = Loop.IsValid() && Loop.IsFrozen ? Vector2.Zero : moveVelocity;
			HoboLook.Drive( hobo, new Vector3( pace.x, pace.y, 0f ), new Vector3( look.x, look.y, 0f ), Time.Now < attackUntil );
		}

		PaintDressed( flash, frozen );

		if ( plateBroken && shieldPlate.IsValid() && Time.Now - plateHitAt >= PlateFlashTime )
			DropPlate();

		if ( shieldPlate.IsValid() )
		{
			shieldPlate.Enabled = true;
			var plateRotation = Ease( shieldPlate.WorldRotation, Blocks.FlatFacing( ShieldFacing ), 10f );
			var facing = plateRotation.Forward;
			var age = Time.Now - plateHitAt;
			var kick = 0f;
			var white = 0f;
			if ( age >= 0f && age < PlateFlashTime )
			{
				var fade = 1f - age / PlateFlashTime;
				kick = MathF.Sin( age * 140f ) * PlateShakeAmp * fade;
				white = 1f;
			}

			shieldPlate.WorldPosition = WorldPosition + facing.WithZ( 0f ) * shieldReach + Vector3.Up * shieldLift + plateRotation.Right * kick;
			shieldPlate.WorldRotation = plateRotation;

			if ( shieldMesh.IsValid() )
			{
				Blocks.NoEnemyShadow( shieldMesh );
				var baseTint = Kind == EnemyKind.Shardguard
					? Color.Lerp( Color.White, plateHits > 0 ? GlassCrackPlate : ShardguardTint, plateHits > 0 ? 0.35f : 0.45f )
					: Color.White;
				shieldMesh.Tint = baseTint;
				if ( stunFx.IsValid() && white <= 0f )
					shieldMesh.Tint = Color.Lerp( shieldMesh.Tint, new Color( 1f, 0.78f, 0.18f ), 0.55f );
				shieldMesh.Attributes.Set( "HitFlash", white );
			}
		}

		var marks = MarksThisFrame();
		if ( outline.IsValid() )
		{
			if ( GraphicsProfile.CircleSegments < 3 )
			{
				outline.Clear();
			}
			else if ( marks )
			{
				outline.HeadTint = tint;
				outline.TailTint = tint;
				outline.Apply();
				outline.SetPoints( CirclePoints() );
			}
		}

		if ( marks )
			PaintHealth( flash );
	}

	void BuildShield()
	{
		shieldPlate = Scene.CreateObject();
		shieldPlate.Name = "Shield";
		shieldPlate.Parent = GameObject;

		var meshObject = Scene.CreateObject();
		meshObject.Name = "Shield Mesh";
		meshObject.Parent = shieldPlate;

		shieldMesh = meshObject.AddComponent<ModelRenderer>();
		var model = Model.Load( bossPlate ? BossShieldModelPath : ShieldModelPath );
		shieldMesh.Model = model;
		var materialPath = bossPlate ? BossShieldMaterialPath : ShieldMaterialPath;
		shieldMesh.MaterialOverride = Material.Load( materialPath );
		shieldMesh.Tint = Color.White;
		Blocks.NoEnemyShadow( shieldMesh );

		var bounds = model.IsValid() ? model.Bounds : default;
		var height = bounds.Size.z;
		var targetHeight = Kind == EnemyKind.Core ? MathF.Max( ShieldHeight, headTop * 0.62f ) : ShieldHeight;
		var scale = height > 1f ? targetHeight / height : 1f;
		var yaw = Rotation.FromYaw( -90f );
		meshObject.LocalRotation = yaw;
		meshObject.LocalScale = Vector3.One * scale;
		meshObject.LocalPosition = -(yaw * bounds.Center) * scale;

		var gap = Kind == EnemyKind.Core ? MathF.Max( ShieldGap, headTop * 0.18f ) : ShieldGap;
		shieldReach = gap + bounds.Size.y * scale * 0.5f;
		shieldLift = height * scale * 0.5f + 8f;

		var facing = Blocks.FlatFacing( ShieldFacing );
		shieldPlate.WorldRotation = facing;
		shieldPlate.WorldPosition = WorldPosition + facing.Forward * shieldReach + Vector3.Up * shieldLift;
		plateCut = new ShieldBreak( meshObject, materialPath );
	}

	void RebuildVisuals()
	{
		if ( body.IsValid() && builtKind == Kind )
			return;

		body?.Destroy();
		shieldPlate?.Destroy();
		shieldMesh = null;
		plateCut = null;
		outline?.GameObject?.Destroy();
		hpBack?.GameObject?.Destroy();
		hpFill?.GameObject?.Destroy();
		foreach ( var pip in hpPips )
			pip?.GameObject?.Destroy();

		hpPips.Clear();
		outline = null;
		hpBack = null;
		hpFill = null;
		builtKind = Kind;

		body = Scene.CreateObject();
		body.Name = "Enemy Body";
		body.Parent = GameObject;
		body.LocalPosition = Vector3.Zero;
		body.WorldRotation = Blocks.FlatFacing( LookFlat );
		if ( Kind == EnemyKind.Lens )
			body.WorldRotation *= LensLook.FaceYaw;

		dressed.Clear();
		if ( Kind == EnemyKind.Lens )
		{
			var height = TerryLook.CitizenHeight * 4.6f;
			hobo = LensLook.Attach( body, height );
			headTop = height;
		}
		else
		{
			var height = Kind == EnemyKind.Core ? TerryLook.Height( true ) : TerryLook.Height( false );
			var hoboModel = Kind is EnemyKind.Shooter or EnemyKind.Blocker ? HoboLook.ShooterModelPath : HoboLook.ModelPath;
			hobo = HoboLook.Attach( body, height, hoboModel );
			if ( Kind == EnemyKind.Blocker && hobo.IsValid() )
				hobo.Tint = BlockerTint;
			headTop = HoboLook.TopOf( height, hoboModel );
		}

		if ( Kind == EnemyKind.Core )
			bossPlate = true;

		if ( Kind == EnemyKind.Core || Kind == EnemyKind.Shardguard || (Kind == EnemyKind.Shield && !plateBroken) )
			BuildShield();

		var tint = LiveTint;

		var outlineObject = Scene.CreateObject();
		outlineObject.Name = "Hit Circle";
		outlineObject.Parent = GameObject;

		outline = outlineObject.AddComponent<PolyLine>();
		outline.HeadWidth = 3f;
		outline.TailWidth = 3f;
		outline.HeadTint = tint;
		outline.TailTint = tint;
		outline.Apply();

		barWidth = Locations.IsBoss( Kind ) ? 26f : 16f;
		hpBack = MakeLine( "Hp Back", barWidth, BarBack );
		hpFill = MakeLine( "Hp Fill", barWidth - 6f, tint );
	}

	static Rotation Ease( Rotation from, Rotation to, float rate )
	{
		if ( Time.Delta <= 0.0001f )
			return to;

		return Rotation.Slerp( from, to, 1f - MathF.Exp( -rate * Time.Delta ) );
	}

	PolyLine MakeLine( string name, float width, Color tint )
	{
		var go = Scene.CreateObject();
		go.Name = name;
		go.Parent = GameObject;

		var line = go.AddComponent<PolyLine>();
		line.HeadWidth = width;
		line.TailWidth = width;
		line.HeadTint = tint;
		line.TailTint = tint;
		line.HardCaps = true;
		line.Solid = true;
		line.Apply();
		return line;
	}

	void PaintHealth( float flash )
	{
		if ( !hpBack.IsValid() || !hpFill.IsValid() )
			return;

		var ratio = MaxHealth <= 0 ? 0f : Math.Clamp( Health / (float)MaxHealth, 0f, 1f );
		var tint = Color.Lerp( HealthTint( ratio ), HurtTint, flash );
		if ( Bleeding )
			tint = Color.Lerp( tint, new Color( 0.85f, 0.05f, 0.08f ), 0.7f );
		var camera = Scene.Camera;
		var rot = camera.IsValid() ? camera.WorldRotation : Rotation.Identity;
		var boss = Locations.IsBoss( Kind );
		var head = headTop + 24f;
		var half = boss ? 130f : 64f;
		var center = WorldPosition + Vector3.Up * head - rot.Forward * 28f;
		var left = center - rot.Right * half;
		var right = center + rot.Right * half;

		hpBack.HeadTint = BarBack;
		hpBack.TailTint = BarBack;
		hpBack.Apply();
		ShowSpan( hpBack, left, right );

		if ( Health <= 0 || ratio <= 0f )
		{
			hpFill.Clear();
			PaintPips( rot, left, right, 0 );
			return;
		}

		var front = rot.Forward * -14f;
		var edge = rot.Right * BarInset;
		var span = (half - BarInset) * 2f;
		hpFill.HeadTint = tint;
		hpFill.TailTint = tint;
		hpFill.Apply();
		ShowSpan( hpFill, left + front + edge, left + front + edge + rot.Right * (span * ratio) );

		PaintPips( rot, left + edge, right - edge, MaxHealth );
	}

	bool MarksThisFrame()
	{
		FxBudget.Touch();
		var crowd = Loop.IsValid() ? Loop.Enemies.Count : 1;
		var stride = crowd > 24 ? 3 : crowd > 12 ? 2 : 1;
		return (FxBudget.Frame + markSlot) % stride == 0;
	}

	bool DetailedMarks()
	{
		if ( markDetail < 0 )
			markDetail = (!Loop.IsValid() || Loop.Enemies.Count <= 8) ? 1 : 0;

		return markDetail == 1;
	}

	void PaintPips( Rotation rot, Vector3 left, Vector3 right, int steps )
	{
		var want = DetailedMarks() && steps > 1 && steps <= PipLimit ? steps - 1 : 0;

		while ( hpPips.Count > want )
		{
			var last = hpPips[^1];
			hpPips.RemoveAt( hpPips.Count - 1 );
			if ( last.IsValid() )
				last.GameObject.Destroy();
		}

		while ( hpPips.Count < want )
			hpPips.Add( MakeLine( "Hp Pip", MathF.Max( 2f, barWidth * 0.18f ), BarBack ) );

		if ( hpPips.Count == 0 )
			return;

		var front = rot.Forward * -22f;
		var up = rot.Up * ((barWidth - BarInset * 2f) * 0.5f);

		for ( var i = 0; i < hpPips.Count; i++ )
		{
			var pip = hpPips[i];
			if ( !pip.IsValid() )
				continue;

			if ( i >= want )
			{
				pip.Clear();
				continue;
			}

			var at = Vector3.Lerp( left, right, (i + 1f) / steps ) + front;
			pip.HeadTint = BarBack;
			pip.TailTint = BarBack;
			pip.Apply();
			ShowSpan( pip, at + up, at - up );
		}
	}

	void ShowSpan( PolyLine line, Vector3 from, Vector3 to )
	{
		if ( span.Count != 2 )
		{
			span.Clear();
			span.Add( from );
			span.Add( to );
		}
		else
		{
			span[0] = from;
			span[1] = to;
		}

		line.SetPoints( span );
	}

	void ClearBar()
	{
		hpBack?.Clear();
		hpFill?.Clear();
		foreach ( var pip in hpPips )
			pip?.Clear();
	}

	bool RoundNear()
	{
		if ( !Loop.IsValid() || !Loop.Inventory.IsValid() )
			return false;

		return Loop.Inventory.Reveals( Flat, GameSettings.Enemies.GlimmerReveal );
	}

	static Color HealthTint( float ratio )
	{
		if ( ratio > GameSettings.Boss.Phase2Health )
			return BarHigh;

		return ratio > GameSettings.Boss.Phase3Health ? BarMid : BarLow;
	}

	int RingSegments()
	{
		var cap = Math.Max( 3, GraphicsProfile.CircleSegments );
		if ( ringSegments > 0 )
			return ringSegments;

		var crowd = Loop.IsValid() ? Loop.Enemies.Count : 1;
		ringSegments = crowd > 18 ? Math.Min( cap, 6 )
			: crowd > 8 ? Math.Min( cap, 8 )
			: Math.Min( cap, 12 );
		return ringSegments;
	}

	List<Vector3> CirclePoints()
	{
		var segments = RingSegments();
		if ( circle.Count != segments + 1 )
		{
			circle.Clear();
			for ( var n = 0; n <= segments; n++ )
				circle.Add( Vector3.Zero );
		}

		for ( var i = 0; i <= segments; i++ )
		{
			var angle = MathF.Tau * i / segments;
			circle[i] = Arena.Geometry.ToWorld( Flat + ArenaGeometry.FromAngle( angle ) * Radius, 14f );
		}

		return circle;
	}
}
