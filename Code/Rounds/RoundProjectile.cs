namespace LoopedLoaded;

public sealed class RoundProjectile : Component
{
	[Property] public float BaseSpeed { get; set; } = 950f;
	[Property] public float Radius { get; set; } = 13f;

	public GameLoop Loop { get; private set; }
	public RoundFlight Flight { get; private set; }
	public Vector2 Flat { get; private set; }
	public Vector2 Direction { get; private set; }
	public float Speed { get; private set; }
	public int BouncesLeft { get; private set; }
	public float EnergyLeft { get; private set; }
	public int TargetsHit { get; private set; }
	public int Ricochets { get; private set; }
	public int Kills { get; private set; }
	public Color Tint => Flight.Tint;

	const float StepLength = 18f;
	const string ModelPath = "models/projectile.vmdl";
	const float FaceYaw = -90f;

	public static float BodyDiameter( float radius ) => MathF.Max( 8f, radius * 2f ) * 2f;

	public static bool TryAttach( GameObject parent, float diameter, out GameObject pivot )
	{
		pivot = null;
		if ( !parent.IsValid() )
			return false;

		var model = Model.Load( ModelPath );
		var bounds = model.IsValid() ? model.Bounds : default;
		if ( bounds.Size.Length < 0.01f )
			return false;

		pivot = parent.Scene.CreateObject();
		pivot.Name = "Shell";
		pivot.Parent = parent;
		pivot.LocalPosition = Vector3.Zero;
		pivot.LocalRotation = Rotation.Identity;

		var meshObject = parent.Scene.CreateObject();
		meshObject.Name = "Shell Mesh";
		meshObject.Parent = pivot;
		meshObject.LocalRotation = Rotation.Identity;

		var renderer = meshObject.AddComponent<ModelRenderer>();
		renderer.Model = model;
		renderer.Tint = Color.White;
		renderer.RenderType = ModelRenderer.ShadowRenderType.Off;

		var thick = MathF.Max( bounds.Size.y, bounds.Size.z );
		var scale = thick > 0.001f ? diameter / thick : 1f;
		meshObject.LocalScale = Vector3.One * scale;
		meshObject.LocalPosition = -bounds.Center * scale;
		return true;
	}

	public static void Face( GameObject pivot, Vector2 direction )
	{
		if ( !pivot.IsValid() || direction.Length < 0.01f )
			return;

		pivot.LocalRotation = Blocks.FlatFacing( direction ) * Rotation.FromYaw( FaceYaw );
	}

	readonly List<Vector3> trail = new();
	readonly HashSet<Enemy> struck = new();
	ArenaGeometry geometry;
	GameObject shellPivot;
	GameObject sparks;
	PolyLine trailLine;
	PolyLine splashRing;
	bool shellReady;
	int pierceLeft;
	int bored;
	int extraLeft;
	bool exploded;
	bool lensInside;
	bool returning;
	float homeTime;
	float travelled;
	float launchSpeed;

	public void Launch( GameLoop loop, RoundFlight flight, Vector2 origin, Vector2 direction )
	{
		Loop = loop;
		Flight = flight;
		geometry = loop.Geometry;
		Flat = origin;
		Direction = direction.Normal;
		Speed = BaseSpeed * MathF.Max( 0.2f, flight.SpeedScale );
		launchSpeed = Speed;
		BouncesLeft = flight.MaxBounces;
		EnergyLeft = flight.Energy;
		pierceLeft = flight.PierceCharges;
		bored = 0;
		extraLeft = flight.ExtraSplashes;
		exploded = false;
		Ricochets = 0;
		TargetsHit = 0;
		Kills = 0;
		travelled = 0f;
		homeTime = 0f;
		struck.Clear();
		trail.Clear();
		WorldPosition = geometry.ToPlayWorld( Flat );
	}

	protected override void OnStart()
	{
		EnsureShell();
		EnsureSparks();

		var girth = MathF.Max( 0.2f, Radius / 13f );
		GraphicsApply.AddShotLight( GameObject, ShotColors.Player * (Flight.Nail ? 3.5f : 6f), (Flight.Nail ? 260f : 420f) * girth );

		var trailObject = Scene.CreateObject();
		trailObject.Name = "Trail";
		trailObject.Parent = GameObject;

		trailLine = trailObject.AddComponent<PolyLine>();
		trailLine.HeadTint = ShotColors.Player.WithAlpha( 0.22f );
		trailLine.TailTint = ShotColors.Player.WithAlpha( 0.03f );
		trailLine.HeadWidth = (Flight.Nail ? 6f : 12f) * girth;
		trailLine.TailWidth = girth;
		trailLine.HardCaps = true;
		trailLine.Apply();
	}

	protected override void OnUpdate()
	{
		if ( geometry is null || !Loop.IsValid() )
			return;

		EnsureShell();
		EnsureSparks();

		if ( !Loop.IsFrozen )
		{
			var toTravel = Speed * RealTime.Delta;
			var steps = 0;
			var cap = Math.Max( 1, GraphicsProfile.MaxProjectileSteps );
			while ( toTravel > 0.001f )
			{
				steps++;
				var step = steps >= cap ? toTravel : MathF.Min( StepLength, toTravel );
				toTravel -= step;
				if ( !Step( step ) )
					return;
			}

			if ( !returning )
				Contain();
			if ( HitTarget() )
				return;

			WorldPosition = geometry.ToPlayWorld( Flat );
			PushTrail( WorldPosition );
		}

		FaceShell();
		DriveSparks();
		PaintSplash();
	}

	void EnsureShell()
	{
		if ( shellReady || Loop is null )
			return;

		if ( !TryAttach( GameObject, BodyDiameter( Radius ), out shellPivot ) )
			return;

		shellReady = true;
		FaceShell();
	}

	void FaceShell()
	{
		if ( !shellReady )
			return;

		Face( shellPivot, Direction );
	}

	public void NudgeOut()
	{
		if ( geometry is null )
			return;

		var flat = Flat;
		geometry.Eject( ref flat, Radius );
		Flat = flat;
		WorldPosition = geometry.ToPlayWorld( Flat );
	}

	bool Step( float step )
	{
		if ( returning )
			return Home( step );

		var start = Flat;
		var travel = step;
		var guard = 0;
		while ( travel > 0.001f && guard++ < 8 )
		{
			if ( !geometry.TraceRay( Flat, Direction, travel + Radius, out var hit ) )
			{
				EnergyLeft -= travel;
				travelled += travel;
				Flat += Direction * travel;
				travel = 0f;
				break;
			}

			if ( Flight.Ghost && ArenaGeometry.Obstacle( hit.Kind ) )
			{
				var skip = MathF.Min( travel, MathF.Max( 2f, hit.Distance + 2f ) );
				EnergyLeft -= skip;
				travelled += skip;
				Flat += Direction * skip;
				travel -= skip;
				continue;
			}

			if ( !BounceWall( hit, Direction ) )
				return false;

			break;
		}

		BendLens();
		Contain();
		if ( HitShield( start ) )
			return false;

		if ( HitBlock( start ) )
			return false;

		if ( HitTarget() )
			return false;

		if ( EnergyLeft <= 0f && TurnAround( Direction ) )
		{
			Flat += Direction * (Radius + 4f);
			return true;
		}

		if ( BouncesLeft < 0 || EnergyLeft <= 0f )
		{
			Die( true );
			return false;
		}

		return true;
	}

	bool BounceWall( ArenaHit hit, Vector2 incoming )
	{
		EnergyLeft -= MathF.Max( 0f, hit.Distance - Radius );
		travelled += MathF.Max( 0f, hit.Distance );
		PushTrail( geometry.ToPlayWorld( hit.Position ) );
		WallSparks.Spawn( Scene, geometry.ToPlayWorld( hit.Position ), hit.Normal, ShotColors.Player );

		if ( BouncesLeft <= 0 && !returning && TurnAround( incoming ) )
		{
			if ( !GameObject.IsValid() )
				return false;

			Flat = hit.Position + Direction * (Radius + 8f);
			StrikeWall( hit, incoming );
			return true;
		}

		if ( returning )
		{
			Flat += Direction * MathF.Max( Radius + 4f, hit.Distance + Radius + 4f );
			return true;
		}

		var normal = hit.Normal;
		Flat = hit.Position + normal * Radius;
		Direction = ArenaGeometry.Reflect( incoming, normal ).Normal;
		Rebound();

		StrikeWall( hit, incoming );
		if ( hit.Kind == WallKind.Panel )
			NudgeOut();

		var world = geometry.ToPlayWorld( Flat );
		ArenaSounds.Ricochet( world );
		ImpactFlash.Spawn( Scene, world, ShotColors.Player, 0.65f );

		if ( BouncesLeft < 0 )
		{
			Die( true );
			return false;
		}

		return true;
	}

	void Contain()
	{
		var flat = Flat;
		var direction = Direction;
		if ( !geometry.Contain( ref flat, ref direction, Radius ) )
			return;

		Flat = flat;
		Direction = direction;
	}

	void BendLens()
	{
		if ( !Loop.InBossFight || Loop.Location != RunLocation.Glass )
		{
			lensInside = false;
			return;
		}

		var inside = Flat.Length < geometry.CoreRadius;
		if ( inside && !lensInside )
		{
			var ang = MathX.DegreeToRadian( 15f );
			var c = MathF.Cos( -ang );
			var s = MathF.Sin( -ang );
			Direction = new Vector2( Direction.x * c - Direction.y * s, Direction.x * s + Direction.y * c ).Normal;
			ArenaSounds.Crack( geometry.ToPlayWorld( Flat ) );
		}

		lensInside = inside;
	}

	// Lens shields: one touch breaks them and stops the round, whatever its upgrades (pierce, ghost, ...).
	bool HitShield( Vector2 from )
	{
		if ( returning || Loop.Shields.Count == 0 )
			return false;

		for ( var i = Loop.Shields.Count - 1; i >= 0; i-- )
		{
			if ( i >= Loop.Shields.Count )
				continue;

			var shield = Loop.Shields[i];
			if ( !shield.IsValid() || !shield.Crosses( from, Flat, Radius, out var at ) )
				continue;

			var hitFlat = from + (Flat - from) * at;
			shield.Hit( geometry.ToPlayWorld( hitFlat ), -Direction );
			Die( true );
			return true;
		}

		return false;
	}

	// Path blocks: any round that still deals damage breaks one. A piercing round spends a charge and flies on;
	// anything else is spent on the cube. A round with no damage left (range falloff) passes it by.
	bool HitBlock( Vector2 from )
	{
		if ( returning || Loop.PathBlocks.Count == 0 || ShotDamage() <= 0 )
			return false;

		var block = PathBlock.Nearest( Loop, from, Flat, Radius, out var reach );
		if ( block is null )
			return false;

		var at = from + Direction * reach;
		PushTrail( geometry.ToPlayWorld( at ) );
		block.Break();

		if ( pierceLeft > 0 )
		{
			pierceLeft--;
			bored++;
			ExplodeAt( at );
			return false;
		}

		Flat = at;
		Die( true );
		return true;
	}

	bool HitTarget()
	{
		Loop.BeginEnemyScan();
		try
		{
			return ScanTargets();
		}
		finally
		{
			if ( Loop.IsValid() )
				Loop.EndEnemyScan();
		}
	}

	bool ScanTargets()
	{
		if ( returning )
			return false;

		foreach ( var target in Loop.Enemies )
		{
			if ( !target.IsValid() || !target.Alive || struck.Contains( target ) )
				continue;

			var offset = Flat - target.Flat;
			var reach = target.Radius + Radius;
			var dist = offset.Length;
			if ( dist > reach )
				continue;

			var normal = dist < 0.01f ? -Direction : offset.Normal;
			PushTrail( geometry.ToPlayWorld( Flat ) );

			if ( target.BlocksFrom( Direction, this ) )
			{
				target.SoakPlate( ShotDamage(), geometry.ToPlayWorld( Flat ), -Direction );
				if ( Locations.IsBoss( target.Kind ) )
					Loop.NoteArmor();

				if ( !BounceOff( target.Flat, normal, reach ) )
					return true;

				continue;
			}

			var damage = ShotDamage();
			if ( damage > 0 && Flight.RampPierce && pierceLeft > 0 )
				damage += bored;
			if ( damage > 0 && Flight.Bite && Loop.Inventory.IsValid() && Loop.Inventory.BiteReady( target, Flight.BurstId, Flight.VolleyIndex ) )
				damage += 1;
			if ( Loop.Inventory.IsValid() )
				Loop.Inventory.NoteBite( target, Flight.BurstId, Flight.VolleyIndex );
			struck.Add( target );
			if ( damage > 0 )
				target.Damage( damage, this );

			TargetsHit++;

			if ( Flight.Volley is { } crowd && crowd.TryCrowd( target ) )
			{
				var away = Loop.Runner.IsValid() ? target.Flat - Loop.Runner.Flat : -Direction;
				var gap = away.Length;
				if ( gap < 0.01f )
				{
					away = normal;
					gap = 0f;
				}

				if ( Flight.KickForce > 1f && gap <= Flight.KickRange )
					target.Shove( away.Normal * Flight.KickForce );

				if ( Flight.StunTime > 0.01f )
					target.Stun( Flight.StunTime );
			}

			ExplodeAt( target.Flat );

			if ( !target.Alive )
				Kills++;

			if ( pierceLeft > 0 )
			{
				pierceLeft--;
				bored++;
				Flat = target.Flat + Direction * (reach + 4f);
				continue;
			}

			if ( !BounceOff( target.Flat, normal, reach ) )
				return true;
		}

		return false;
	}

	bool BounceOff( Vector2 from, Vector2 normal, float reach )
	{
		var incoming = Direction;
		if ( BouncesLeft <= 0 && TurnAround( incoming ) )
		{
			Flat = from + Direction * (reach + 4f);
			return false;
		}

		if ( returning )
		{
			Flat = from + Direction * (reach + 4f);
			return true;
		}

		Flat = from + normal * (reach + 1f);
		Direction = ArenaGeometry.Reflect( incoming, normal ).Normal;
		Rebound();

		var world = geometry.ToPlayWorld( Flat );
		ArenaSounds.Ricochet( world );
		ImpactFlash.Spawn( Scene, world, ShotColors.Player, 0.9f );

		if ( BouncesLeft < 0 )
		{
			Die();
			return false;
		}

		return true;
	}

	bool TurnAround( Vector2 heading )
	{
		if ( !Flight.Fetch || returning || !Loop.IsValid() || !Loop.Runner.IsValid() )
			return false;

		var to = Loop.Runner.Flat - Flat;
		returning = true;
		EnergyLeft = MathF.Max( EnergyLeft, to.Length + 64f );
		struck.Clear();
		bored = 0;
		Direction = to.Length > 1f ? to.Normal : (heading.Length > 0.01f ? -heading.Normal : Direction);
		return true;
	}

	bool Home( float step )
	{
		if ( !Loop.IsValid() || !Loop.Runner.IsValid() )
		{
			Arrive();
			return false;
		}

		var to = Loop.Runner.Flat - Flat;
		var dist = to.Length;
		var reach = Loop.Runner.PlayerRadius + Radius + 12f;
		if ( dist <= reach )
		{
			Arrive();
			return false;
		}

		// Never let the player outrun a returning round (clear boost / dash can exceed bullet speed).
		var runner = Loop.Runner;
		var chase = runner.Speed * runner.SpeedScale * (runner.Dashing ? 3f : 1f) * 1.5f;
		var boost = Speed > 1f ? MathF.Max( 1f, chase / Speed ) : 1f;
		homeTime += step / MathF.Max( 1f, Speed );
		boost *= 1f + MathF.Min( 3f, homeTime * 1.5f );

		Direction = to / dist;
		var move = MathF.Min( step * boost, dist - reach );
		var from = Flat;
		var finishes = move >= dist - reach - 0.05f;
		Flat += Direction * move;
		travelled += move;
		GrazeReturn( from, finishes ? Loop.Runner.Flat : Flat );
		if ( finishes )
		{
			Arrive();
			return false;
		}

		return true;
	}

	void GrazeReturn( Vector2 from, Vector2 to )
	{
		if ( !Flight.FetchHarm || !Loop.IsValid() )
			return;

		Loop.BeginEnemyScan();
		try
		{
			foreach ( var target in Loop.Enemies )
			{
				if ( !target.IsValid() || !target.Alive || struck.Contains( target ) )
					continue;

				var reach = target.Radius + Radius;
				if ( RoundCombat.PointSegment( target.Flat, from, to ) > reach )
					continue;

				if ( target.BlocksDamage( Direction, this ) )
				{
					target.SoakPlate( ShotDamage( true ), geometry.ToPlayWorld( target.Flat ), -Direction );
					continue;
				}

				struck.Add( target );
				var damage = ShotDamage( true );
				if ( damage <= 0 )
					continue;

				target.Damage( damage, this );
				TargetsHit++;
				if ( !target.Alive )
					Kills++;
			}
		}
		finally
		{
			if ( Loop.IsValid() )
				Loop.EndEnemyScan();
		}
	}

	void Arrive()
	{
		if ( Flight.Volley is { } volley )
		{
			volley.LastFlat = Flat;
			volley.Alive--;
			if ( volley.Alive <= 0 && !volley.Closed )
			{
				volley.Closed = true;
				if ( Loop.IsValid() && Loop.Inventory.IsValid() && !Loop.Inventory.CatchRound() )
					Loop.Inventory.DropSpent( Flat );
			}
		}
		else if ( Loop.IsValid() && Loop.Inventory.IsValid() && !Loop.Inventory.CatchRound() )
			Loop.Inventory.DropSpent( Flat );

		ReleaseSparks();
		GameObject.Destroy();
	}

	void StrikeWall( ArenaHit hit, Vector2 incoming )
	{
		if ( !Loop.Arena.IsValid() )
			return;

		if ( hit.Kind == WallKind.Panel )
			Loop.Arena.StrikeBoard( hit.WallIndex, hit.Position, hit.Normal, 0f, false );
		else if ( hit.Kind == WallKind.Spin )
			Loop.Arena.PushSpinner( hit.WallIndex, hit.Position, incoming );
	}

	void Rebound()
	{
		BouncesLeft--;
		Ricochets++;
		if ( Flight.BounceSpeed > 0f )
			Speed = launchSpeed * (1f + Ricochets * Flight.BounceSpeed);
	}

	int ShotDamage( bool ignoreFalloff = false )
	{
		if ( !ignoreFalloff && Flight.Falloff > 1f && travelled > Flight.Falloff )
			return 0;

		var damage = Math.Max( 0, Flight.Damage );
		if ( Flight.BounceDamage > 0 )
			damage += Ricochets * Flight.BounceDamage;

		return damage;
	}

	int SplashDamage() => Math.Max( 1, Flight.SplashDamage );

	bool CanSplash()
	{
		if ( Flight.ExplosiveRadius <= 1f )
			return false;

		if ( exploded )
			return extraLeft > 0;

		if ( Flight.Volley is null )
			return true;

		return Flight.Volley.CanFirstSplash();
	}

	void ExplodeAt( Vector2 at )
	{
		if ( !CanSplash() )
			return;

		if ( !exploded )
		{
			if ( Flight.Volley is not null && !Flight.Volley.TrySplash() )
				return;

			exploded = true;
		}
		else
			extraLeft--;

		RoundCombat.Blast( Loop, at, Flight.ExplosiveRadius, SplashDamage(), this, ShotColors.Player, Flight.FriendlySplash );
	}

	void Die( bool spent = false )
	{
		if ( TurnAround( Direction ) )
		{
			Flat += Direction * (Radius + 4f);
			return;
		}

		if ( spent )
			ExplodeAt( Flat );

		if ( Flight.Volley is { } volley )
		{
			volley.LastFlat = Flat;
			volley.Alive--;
			if ( volley.Alive <= 0 && !volley.Closed )
			{
				volley.Closed = true;
				if ( Loop.IsValid() )
					Loop.Inventory?.DropSpent( Flat );
			}
		}

		ReleaseSparks();
		GameObject.Destroy();
	}

	void EnsureSparks()
	{
		if ( GraphicsProfile.MaxParticles <= 0 )
		{
			if ( sparks.IsValid() )
			{
				sparks.Destroy();
				sparks = null;
			}

			return;
		}

		if ( sparks.IsValid() )
			return;

		var texture = Texture.Load( "textures/projectile_particle.png" );
		if ( !texture.IsValid() )
			return;

		sparks = Scene.CreateObject();
		sparks.Name = "Shot Particles";
		sparks.Parent = GameObject;
		sparks.LocalPosition = Vector3.Zero;

		var effect = sparks.AddComponent<ParticleEffect>();
		effect.MaxParticles = SparkBudget();
		effect.Lifetime = 0.4f;
		effect.LocalSpace = 0f;
		effect.ApplyAlpha = true;
		effect.Alpha = 1f;
		effect.ApplyShape = true;
		var size = BodyDiameter( Radius ) * 0.2f;
		var startSize = size * 2.15f;
		var endSize = size * 0.45f;
		effect.Scale = startSize;
		effect.ApplyRotation = true;
		effect.InitialRoll = PerParticle( -22f, 22f );
		var life = sparks.AddComponent<ShotSparkLife>();
		life.StartSize = startSize;
		life.EndSize = endSize;
		effect.Damping = 2f;
		effect.Brightness = 1.6f;
		effect.Tint = Color.White;

		var renderer = sparks.AddComponent<ParticleSpriteRenderer>();
		renderer.Sprite = Sprite.FromTexture( texture );
		renderer.Additive = true;
		renderer.Lighting = false;
		renderer.Shadows = false;
		renderer.Opaque = false;
		renderer.FaceVelocity = true;
		renderer.RotationOffset = 75f;
		renderer.Alignment = ParticleSpriteRenderer.BillboardAlignment.LookAtCamera;
		renderer.TextureFilter = Sandbox.Rendering.FilterMode.Point;

		var emitter = sparks.AddComponent<ParticleSphereEmitter>();
		emitter.Loop = true;
		emitter.Duration = 0.5f;
		emitter.Radius = 1f;
		emitter.Rate = 0f;
		emitter.RateOverDistance = 5f;
	}

	void DriveSparks()
	{
		if ( !sparks.IsValid() )
			return;

		var effect = sparks.GetComponent<ParticleEffect>();
		if ( !effect.IsValid() )
			return;

		effect.MaxParticles = SparkBudget();
		var frozen = Loop.IsValid() && Loop.IsFrozen;
		var scale = Scene.IsValid() ? Scene.TimeScale : 1f;
		effect.TimeScale = frozen || scale < 0.05f ? 0f : 1f / scale;
		effect.InitialVelocity = new Vector3( -Direction.x, -Direction.y, 0f ) * 140f;
	}

	int SparkBudget()
	{
		var cap = GraphicsProfile.MaxParticles;
		if ( cap <= 16 || !Loop.IsValid() || !Loop.Inventory.IsValid() )
			return cap;

		var live = Loop.Inventory.Live.Count;
		if ( live > 12 )
			return Math.Max( 8, cap / 4 );

		if ( live > 6 )
			return Math.Max( 12, cap / 2 );

		return cap;
	}

	static ParticleFloat PerParticle( float min, float max ) => new()
	{
		Type = ParticleFloat.ValueType.Range,
		Evaluation = ParticleFloat.EvaluationType.Seed,
		ConstantA = min,
		ConstantB = max
	};

	void ReleaseSparks()
	{
		if ( !sparks.IsValid() )
			return;

		sparks.Parent = null;
		var fade = sparks.AddComponent<ShotSparkFade>();
		fade.Arm( 0.45f );
		sparks = null;
	}

	void PushTrail( Vector3 point )
	{
		trail.Add( point );

		var keep = GraphicsProfile.TrailPoints;
		if ( keep > 16 && Loop.IsValid() && Loop.Inventory.IsValid() && Loop.Inventory.Live.Count > 8 )
			keep = 16;

		while ( trail.Count > keep )
			trail.RemoveAt( 0 );

		trailLine?.SetPoints( trail );
	}

	void PaintSplash()
	{
		if ( !GraphicsProfile.SplashRings || !CanSplash() || geometry is null )
		{
			splashRing?.Clear();
			return;
		}

		if ( !splashRing.IsValid() )
		{
			var go = Scene.CreateObject();
			go.Name = "Splash";
			go.Parent = GameObject;
			splashRing = go.AddComponent<PolyLine>();
		}

		var tint = RoundCombat.RingTint( Flight.FriendlySplash );
		splashRing.HeadTint = tint;
		splashRing.TailTint = tint * 0.35f;
		splashRing.HeadWidth = 3.5f;
		splashRing.TailWidth = 3.5f;
		splashRing.Apply();
		splashRing.SetPoints( RoundCombat.Circle( geometry, Flat, Flight.ExplosiveRadius, 8 ) );
	}
}

sealed class ShotSparkLife : ParticleController
{
	public float StartSize { get; set; }
	public float EndSize { get; set; }

	protected override void OnParticleCreated( Particle p )
	{
		p.StartScale *= Random.Shared.Float( 0.9f, 1.1f );
	}

	protected override void OnAfterStep( float delta )
	{
		var particles = ParticleEffect?.Particles;
		if ( particles is null )
			return;

		for ( var i = 0; i < particles.Count; i++ )
		{
			var p = particles[i];
			var life = p.DeathTime - p.BornTime;
			var t = life > 0.0001f ? p.Age / life : 0f;
			if ( t < 0f )
				t = 0f;
			if ( t > 1f )
				t = 1f;

			p.Size = p.StartScale * (StartSize + (EndSize - StartSize) * t);
			p.Alpha = 1f - t;
		}
	}
}

sealed class ShotSparkFade : Component
{
	float dieAt;

	public void Arm( float life )
	{
		dieAt = RealTime.Now + life;
		var emitter = GetComponent<ParticleEmitter>();
		if ( emitter.IsValid() )
		{
			emitter.Rate = 0f;
			emitter.RateOverDistance = 0f;
		}
	}

	protected override void OnUpdate()
	{
		if ( RealTime.Now >= dieAt )
			GameObject.Destroy();
	}
}

