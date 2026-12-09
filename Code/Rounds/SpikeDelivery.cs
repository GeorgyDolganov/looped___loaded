namespace LoopedLoaded;

// One round held until every planted cube of that shot is gone. A flight that ends without a cube releases its own share.
public sealed class SpikeHold
{
	public int Left;
	public Vector2 From;
	public RoundInventory Inventory;
	bool returned;

	public void ReleaseOne( Vector2 at )
	{
		if ( returned )
			return;

		From = at;
		Left = Math.Max( 0, Left - 1 );
		if ( Left > 0 )
			return;

		returned = true;
		if ( Inventory.IsValid() )
			Inventory.DropSpent( From );
	}
}

// A spike round flying under bullet rules. Touching an enemy spends it as one pellet and plants nothing.
// A clear flight plants where it ends. It does not turn around toward the player.
public sealed class SpikeDelivery : Component
{
	const float BaseSpeed = 950f;
	const float StepLength = 18f;

	public Vector2 Flat => flight.Flat;

	Flight flight;
	GameLoop loop;
	SpikeHold hold;
	GunRecipe recipe;
	int share;
	float life;
	bool mine;
	int ticks;
	Color tint;
	bool armed;
	bool done;
	GameObject shell;

	public static List<Vector2> Predict( ArenaGeometry geometry, GameLoop loop, Vector2 from, Vector2 to, GunRecipe gun )
	{
		var path = new List<Vector2> { from };
		if ( geometry is null )
			return path;

		var flight = Flight.Begin( from, to, gun );
		var cap = (int)(gun.Energy / StepLength) + Math.Max( 0, gun.Bounces ) * 8 + 8;
		var guard = 0;
		while ( !flight.Done && guard++ < Math.Clamp( cap, 8, 1200 ) )
		{
			var facing = flight.Direction;
			flight.Advance( geometry, loop, StepLength, null, false );
			var turned = Vector2.Dot( facing, flight.Direction ) < 0.999f;
			if ( (flight.Done || turned) && (flight.Flat - path[^1]).LengthSquared > 1f )
				path.Add( flight.Flat );
		}

		if ( (flight.Flat - path[^1]).LengthSquared > 1f )
			path.Add( flight.Flat );

		return path;
	}

	public static void Launch( GameLoop loop, Vector2 from, Vector2 to, GunRecipe recipe, int share, float life, bool mine, int ticks, Color tint, SpikeHold hold )
	{
		if ( !loop.IsValid() || !loop.Scene.IsValid() )
		{
			hold?.ReleaseOne( to );
			return;
		}

		var go = loop.Scene.CreateObject();
		go.Name = "Spike Delivery";
		var fly = go.AddComponent<SpikeDelivery>();
		fly.Arm( loop, from, to, recipe, share, life, mine, ticks, tint, hold );
	}

	void Arm( GameLoop host, Vector2 from, Vector2 to, GunRecipe gun, int pelletShare, float spikeLife, bool isMine, int tickCount, Color color, SpikeHold shot )
	{
		loop = host;
		flight = Flight.Begin( from, to, gun );
		flight.Share = pelletShare;
		recipe = gun;
		share = pelletShare;
		life = spikeLife;
		mine = isMine;
		ticks = tickCount;
		tint = color;
		hold = shot;

		if ( RoundProjectile.TryAttach( GameObject, RoundProjectile.BodyDiameter( flight.Radius ), out shell ) )
			RoundProjectile.Face( shell, flight.Direction );

		GameObject.WorldPosition = host.Geometry.ToPlayWorld( flight.Flat );
		host.Deliveries.Add( this );
		armed = true;

		if ( flight.Done )
			Plant();
	}

	public void Cancel()
	{
		if ( done )
			return;

		done = true;
		if ( loop.IsValid() )
			loop.Deliveries.Remove( this );

		hold?.ReleaseOne( flight.Flat );
		if ( GameObject.IsValid() )
			GameObject.Destroy();
	}

	protected override void OnDestroy()
	{
		if ( done )
		{
			if ( loop.IsValid() )
				loop.Deliveries.Remove( this );
			return;
		}

		done = true;
		if ( loop.IsValid() )
			loop.Deliveries.Remove( this );

		hold?.ReleaseOne( flight.Flat );
	}

	protected override void OnUpdate()
	{
		if ( !armed || done || !loop.IsValid() || loop.IsFrozen )
			return;

		var geometry = loop.Geometry;
		if ( geometry is null )
			return;

		var toTravel = flight.Speed * RealTime.Delta;
		var steps = 0;
		var cap = Math.Max( 1, GraphicsProfile.MaxProjectileSteps );
		while ( toTravel > 0.001f && !flight.Done )
		{
			steps++;
			var step = steps >= cap ? toTravel : MathF.Min( StepLength, toTravel );
			toTravel -= step;
			flight.Advance( geometry, loop, step, Scene, true );
		}

		if ( flight.Done )
		{
			Plant();
			return;
		}

		GameObject.WorldPosition = geometry.ToPlayWorld( flight.Flat );
		RoundProjectile.Face( shell, flight.Direction );
	}

	void Plant()
	{
		if ( done )
			return;

		done = true;
		if ( loop.IsValid() )
			loop.Deliveries.Remove( this );

		if ( flight.Touched )
			hold?.ReleaseOne( flight.Flat );
		else
			FloorSpike.Spawn( loop, flight.Flat, recipe, share, life, mine, ticks, tint, hold );

		if ( GameObject.IsValid() )
			GameObject.Destroy();
	}

	sealed class Flight
	{
		public Vector2 Flat;
		public Vector2 Direction;
		public float Speed;
		public float Energy;
		public float Radius;
		public bool Done;
		public bool Touched;
		public int Share;

		readonly HashSet<Enemy> struck = new();
		readonly HashSet<Enemy> shoved = new();
		Vector2? aim;
		int bounces;
		int pierce;
		int bored;
		int ricochets;
		int bounceDamage;
		int splashDamage;
		int extraSplash;
		float launchSpeed;
		float bounceSpeed;
		float falloff;
		float kickForce;
		float kickRange;
		float stunTime;
		float splash;
		float travelled;
		bool ghost;
		bool friendly;
		bool ramp;
		bool splashed;
		bool lensInside;

		public static Flight Begin( Vector2 from, Vector2 to, GunRecipe gun )
		{
			var delta = to - from;
			var flight = new Flight
			{
				Flat = from,
				Direction = delta.Length > 0.01f ? delta.Normal : Vector2.Right,
				aim = to,
				Energy = MathF.Max( 0f, gun.Energy ),
				bounces = Math.Max( 0, gun.Bounces ),
				pierce = Math.Max( 0, gun.Pierce ),
				bounceDamage = gun.BounceDamage,
				splashDamage = gun.SplashDamage,
				extraSplash = gun.ExtraSplash,
				Speed = BaseSpeed * MathF.Max( 0.2f, gun.SpeedScale ),
				bounceSpeed = gun.BounceSpeed,
				falloff = gun.Falloff,
				kickForce = gun.KickForce,
				kickRange = gun.KickRange,
				stunTime = gun.StunTime,
				splash = gun.Splash,
				ghost = gun.Ghost,
				friendly = gun.FriendlySplash,
				ramp = gun.RampPierce,
				Radius = gun.Radius > 1f ? gun.Radius : 13f
			};
			flight.launchSpeed = flight.Speed;
			if ( flight.Energy <= 0.001f )
				flight.Done = true;
			return flight;
		}

		public void Advance( ArenaGeometry geometry, GameLoop loop, float step, Scene scene, bool live )
		{
			if ( Done || geometry is null )
				return;

			var start = Flat;
			var leg = MathF.Min( step, MathF.Max( 0f, Energy ) );
			if ( leg <= 0.001f )
			{
				Done = true;
				return;
			}

			var guard = 0;
			while ( leg > 0.001f && guard++ < 8 && !Done )
			{
				var aimDist = AimDistance();
				var bodyDist = BodyAlong( loop, out var body );
				var reach = leg + Radius;
				var hitWall = geometry.TraceRay( Flat, Direction, reach, out var hit );
				var approach = hitWall ? MathF.Max( 0f, hit.Distance - Radius ) : float.MaxValue;
				var ghostWall = hitWall && ghost && ArenaGeometry.Obstacle( hit.Kind );
				var bodyNear = body.IsValid() && bodyDist <= leg + 0.05f && bodyDist <= aimDist;

				if ( ghostWall && approach <= leg + 0.05f )
				{
					var skip = MathF.Min( leg, MathF.Max( 2f, hit.Distance + 2f ) );
					if ( bodyNear && bodyDist <= skip )
					{
						if ( StrikeBody( geometry, loop, scene, live, body, bodyDist, ref leg ) )
							return;

						continue;
					}

					if ( aimDist <= skip )
					{
						Move( aimDist );
						Done = true;
						return;
					}

					Move( skip );
					leg -= skip;
					continue;
				}

				var blocks = hitWall && approach <= leg + 0.05f;
				if ( bodyNear && (!blocks || bodyDist < approach) )
				{
					if ( StrikeBody( geometry, loop, scene, live, body, bodyDist, ref leg ) )
						return;

					continue;
				}

				if ( blocks && approach < aimDist )
				{
					Bounce( geometry, loop, scene, live, hit, approach );
					if ( Done )
						return;

					break;
				}

				if ( aimDist <= leg )
				{
					Move( aimDist );
					Done = true;
					return;
				}

				Move( leg );
				leg = 0f;
			}

			BendLens( geometry, loop, live );
			Contain( geometry );
			if ( HitShield( loop, scene, live, start ) )
				return;

			if ( Energy <= 0.001f )
				Done = true;
		}

		float AimDistance()
		{
			if ( aim is not Vector2 target )
				return float.MaxValue;

			var to = target - Flat;
			var along = Vector2.Dot( to, Direction );
			if ( along < -0.5f )
				return float.MaxValue;

			var lateral = (to - Direction * along).Length;
			if ( lateral > 6f )
				return float.MaxValue;

			return MathF.Max( 0f, along );
		}

		float BodyAlong( GameLoop loop, out Enemy body )
		{
			body = null;
			var best = float.MaxValue;
			if ( !loop.IsValid() )
				return best;

			foreach ( var enemy in loop.Enemies )
			{
				if ( !enemy.IsValid() || !enemy.Alive || struck.Contains( enemy ) )
					continue;

				var to = enemy.Flat - Flat;
				var along = Vector2.Dot( to, Direction );
				var lateral = (to - Direction * along).Length;
				var reach = enemy.Radius + Radius;
				if ( lateral > reach )
					continue;

				var inset = MathF.Sqrt( MathF.Max( 0f, reach * reach - lateral * lateral ) );
				var hit = along - inset;
				if ( hit < -Radius )
					continue;

				if ( hit < 0f )
					hit = 0f;

				if ( hit >= best )
					continue;

				best = hit;
				body = enemy;
			}

			return best;
		}

		// True when the flight is finished. A preview stops at the contact and deals nothing.
		bool StrikeBody( ArenaGeometry geometry, GameLoop loop, Scene scene, bool live, Enemy body, float distance, ref float leg )
		{
			var used = MathF.Min( leg, MathF.Max( 0f, distance ) );
			Move( used );
			leg -= used;
			Touched = true;
			struck.Add( body );
			if ( !live || !body.IsValid() )
			{
				Done = true;
				return true;
			}

			var offset = Flat - body.Flat;
			var gap = offset.Length;
			var normal = gap < 0.01f ? -Direction : offset.Normal;
			var reach = body.Radius + Radius;
			if ( body.BlocksFrom( Direction, null ) )
			{
				body.SoakPlate( PelletDamage(), geometry.ToPlayWorld( Flat ), -Direction );
				if ( loop.IsValid() && Locations.IsBoss( body.Kind ) )
					loop.NoteArmor();

				return Deflect( geometry, loop, scene, body.Flat, normal, reach );
			}

			var damage = PelletDamage();
			if ( damage > 0 && ramp && pierce > 0 )
				damage += bored;

			if ( damage > 0 )
				body.Damage( damage, null );

			Shove( loop, body, normal );
			Splash( loop, body.Flat );

			if ( pierce > 0 )
			{
				pierce--;
				bored++;
				Flat = body.Flat + Direction * (reach + 4f);
				return false;
			}

			return Deflect( geometry, loop, scene, body.Flat, normal, reach );
		}

		bool Deflect( ArenaGeometry geometry, GameLoop loop, Scene scene, Vector2 from, Vector2 normal, float reach )
		{
			aim = null;
			Flat = from + normal * (reach + 1f);
			if ( bounces <= 0 )
			{
				Done = true;
				return true;
			}

			var incoming = Direction;
			Direction = ArenaGeometry.Reflect( incoming, normal ).Normal;
			bounces--;
			ricochets++;
			if ( bounceSpeed > 0f )
				Speed = launchSpeed * (1f + ricochets * bounceSpeed);

			if ( !loop.IsValid() )
				return false;

			var world = geometry.ToPlayWorld( Flat );
			ArenaSounds.Ricochet( world );
			if ( scene.IsValid() )
				ImpactFlash.Spawn( scene, world, ShotColors.Player, 0.9f );

			return false;
		}

		void Shove( GameLoop loop, Enemy body, Vector2 normal )
		{
			if ( !shoved.Add( body ) || !body.IsValid() )
				return;

			var away = loop.IsValid() && loop.Runner.IsValid() ? body.Flat - loop.Runner.Flat : normal;
			var gap = away.Length;
			if ( gap < 0.01f )
			{
				away = normal;
				gap = 0f;
			}

			if ( kickForce > 1f && gap <= kickRange )
				body.Shove( away.Normal * kickForce );

			if ( stunTime > 0.01f )
				body.Stun( stunTime );
		}

		void Splash( GameLoop loop, Vector2 at )
		{
			if ( splashed || splash <= 1f || !loop.IsValid() )
				return;

			splashed = true;
			var damage = Math.Max( 1, splashDamage );
			var blasts = 1 + Math.Max( 0, extraSplash );
			for ( var i = 0; i < blasts; i++ )
				RoundCombat.Blast( loop, at, splash, damage, null, ShotColors.Player, friendly, breakBlocks: false );
		}

		int PelletDamage()
		{
			if ( falloff > 1f && travelled > falloff )
				return 0;

			var damage = Math.Max( 0, Share );
			if ( bounceDamage > 0 )
				damage += ricochets * bounceDamage;

			return damage;
		}

		void Move( float distance )
		{
			var used = MathF.Max( 0f, distance );
			Energy -= used;
			travelled += used;
			Flat += Direction * used;
		}

		void Bounce( ArenaGeometry geometry, GameLoop loop, Scene scene, bool live, ArenaHit hit, float approach )
		{
			Move( approach );
			var incoming = Direction;
			Flat = hit.Position + hit.Normal * Radius;
			Strike( loop, scene, live, hit, incoming );
			if ( hit.Kind == WallKind.Panel )
			{
				var flat = Flat;
				geometry.Eject( ref flat, Radius );
				Flat = flat;
			}

			if ( bounces <= 0 )
			{
				Done = true;
				return;
			}

			Direction = ArenaGeometry.Reflect( incoming, hit.Normal ).Normal;
			bounces--;
			ricochets++;
			aim = null;
			if ( bounceSpeed > 0f )
				Speed = launchSpeed * (1f + ricochets * bounceSpeed);

			if ( !live )
				return;

			var world = loop.IsValid() && loop.Geometry is not null ? loop.Geometry.ToPlayWorld( Flat ) : Vector3.Zero;
			ArenaSounds.Ricochet( world );
			if ( scene.IsValid() )
				ImpactFlash.Spawn( scene, world, ShotColors.Player, 0.65f );
		}

		void Strike( GameLoop loop, Scene scene, bool live, ArenaHit hit, Vector2 incoming )
		{
			if ( !live || !loop.IsValid() || !loop.Arena.IsValid() )
				return;

			if ( hit.Kind == WallKind.Panel )
				loop.Arena.StrikeBoard( hit.WallIndex, hit.Position, hit.Normal, 0f, false );
			else if ( hit.Kind == WallKind.Spin )
				loop.Arena.PushSpinner( hit.WallIndex, hit.Position, incoming );

			if ( scene.IsValid() && loop.Geometry is not null )
				WallSparks.Spawn( scene, loop.Geometry.ToPlayWorld( hit.Position ), hit.Normal, ShotColors.Player );
		}

		void BendLens( ArenaGeometry geometry, GameLoop loop, bool live )
		{
			if ( !loop.IsValid() || !loop.InBossFight || loop.Location != RunLocation.Glass )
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
				if ( live )
					ArenaSounds.Crack( geometry.ToPlayWorld( Flat ) );
			}

			lensInside = inside;
		}

		void Contain( ArenaGeometry geometry )
		{
			var flat = Flat;
			var direction = Direction;
			if ( !geometry.Contain( ref flat, ref direction, Radius ) )
				return;

			Flat = flat;
			Direction = direction;
		}

		bool HitShield( GameLoop loop, Scene scene, bool live, Vector2 from )
		{
			if ( !loop.IsValid() || loop.Shields.Count == 0 )
				return false;

			for ( var i = loop.Shields.Count - 1; i >= 0; i-- )
			{
				if ( i >= loop.Shields.Count )
					continue;

				var shield = loop.Shields[i];
				if ( !shield.IsValid() || !shield.Crosses( from, Flat, Radius, out var at ) )
					continue;

				Flat = from + (Flat - from) * at;
				if ( live )
					shield.Hit( loop.Geometry.ToPlayWorld( Flat ), -Direction );
				Done = true;
				return true;
			}

			return false;
		}
	}
}
