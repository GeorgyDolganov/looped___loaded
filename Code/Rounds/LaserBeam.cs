namespace LoopedLoaded;

public sealed class LaserBeam : Component
{
	static readonly Color ChargeFull = new Color( 0.15f, 0.90f, 0.85f );
	static readonly Color ChargeEmpty = new Color( 0.95f, 0.22f, 0.16f );
	const float ArcReach = 220f;

	GameLoop loop;
	GunRecipe recipe;
	Vector2 origin;
	readonly List<PolyLine> lines = new();
	readonly List<(Vector2 A, Vector2 B)> rays = new();
	readonly List<Latch> latches = new();
	readonly List<Contact> graze = new();
	readonly Dictionary<Enemy, int> sear = new();
	int ticksLeft;
	int tickBudget;
	int shape = 1;
	float nextTick;
	bool steer = true;
	Vector2 aimDir = Vector2.Right;
	PolyLine splashRing;
	Vector2 splashAt;
	bool splashLive;

	public int TicksLeft => ticksLeft;
	public int TickBudget => tickBudget;
	public bool Spent => tickBudget > 0 && ticksLeft <= 0;

	public void Arm( GameLoop host, GunRecipe gun )
	{
		loop = host;
		recipe = gun;
		tickBudget = Math.Max( 1, gun.BeamTicks );
		ticksLeft = tickBudget;
		shape = 1;
		nextTick = RealTime.Now;
		steer = true;
		sear.Clear();
	}

	public void FreezeAim() => steer = false;

	public void Aim( Vector2 muzzle, Vector2 dir, GunRecipe gun )
	{
		recipe = gun;
		origin = muzzle;
		aimDir = dir.Normal;
		Build( aimDir );
	}

	public bool Near( Vector2 flat, float radius )
	{
		foreach ( var ray in rays )
		{
			if ( RoundCombat.PointSegment( flat, ray.A, ray.B ) <= radius + recipe.BeamWidth )
				return true;
		}

		return false;
	}

	protected override void OnUpdate()
	{
		if ( !loop.IsValid() || loop.IsFrozen || !loop.Aim.IsValid() )
			return;

		if ( steer )
			Aim( loop.Aim.Muzzle, loop.Aim.Direction, recipe );
		else
			Build( aimDir );
		Strike();
	}

	void Build( Vector2 dir )
	{
		rays.Clear();
		latches.Clear();
		var count = Math.Max( 1, recipe.Count );
		var cone = recipe.Cone;
		var rank = Math.Max( 1, recipe.BeamRank );
		var seed = shape * 9176 + rank * 13;
		var bolts = new List<List<Vector2>>();
		var range = recipe.BeamRange;
		var width = MathF.Max( 8f, recipe.BeamWidth );
		splashLive = false;

		for ( var i = 0; i < count; i++ )
		{
			var heading = ShotSpread.Turn( dir, ShotSpread.Yaw( i, count, cone ) );
			March( i, heading, range, width, rank, seed, bolts, i == count / 2 );
		}

		foreach ( var bolt in bolts )
		{
			for ( var i = 1; i < bolt.Count; i++ )
				rays.Add( (bolt[i - 1], bolt[i]) );
		}

		Draw( bolts, rank );
		PaintSplash();
	}

	void March( int bolt, Vector2 heading, float range, float width, int rank, int seed, List<List<Vector2>> bolts, bool markSplash )
	{
		var geometry = loop.Geometry;
		var main = new List<Vector2> { origin };
		var line = new List<Contact>();
		var hurt = new HashSet<Enemy>();
		var pos = origin;
		var dir = heading.Length > 0.01f ? heading.Normal : Vector2.Right;
		var budget = range;
		var bouncesLeft = Math.Max( 0, recipe.Bounces );
		var ricochets = 0;
		var pierceLeft = Math.Max( 0, recipe.Pierce );
		var arcRico = 0;
		Enemy skipBody = null;

		for ( var hop = 0; hop < 8 && budget > 1f; hop++ )
		{
			var skip = skipBody;
			skipBody = null;
			var end = pos + dir * budget;
			var wall = default( ArenaHit );
			var wallHit = false;
			var span = budget;
			if ( geometry is not null )
			{
				var cursor = pos;
				var remain = budget;
				var slipped = 0;
				while ( remain > 1f && slipped < 8 )
				{
					if ( !geometry.TraceRay( cursor, dir, remain, out wall ) )
					{
						end = pos + dir * budget;
						span = budget;
						wallHit = false;
						break;
					}

					if ( recipe.Ghost && ArenaGeometry.Obstacle( wall.Kind ) )
					{
						var pass = MathF.Min( remain, MathF.Max( 2f, wall.Distance + 2f ) );
						cursor += dir * pass;
						remain -= pass;
						slipped++;
						continue;
					}

					wallHit = true;
					span = MathF.Max( 0f, ArenaGeometry.Dot( wall.Position - pos, dir ) );
					end = wall.Position;
					break;
				}
			}

			var shield = LensShield.Nearest( loop, pos, pos + dir * span, width * 0.5f, out var shieldAt );
			if ( shield is not null )
			{
				var hit = loop.Geometry.ToPlayWorld( pos + dir * shieldAt );
				shield.Hit( hit, -dir, GameSettings.Boss.Lens.ShieldBeamCooldown );
				span = shieldAt;
				end = pos + dir * span;
				wallHit = false;
			}

			// A path block stops the beam. The beam always deals damage, so the cube breaks.
			var block = PathBlock.Nearest( loop, pos, pos + dir * span, width * 0.5f, out var blockAt );
			if ( block is not null )
			{
				block.Break();
				span = blockAt;
				end = pos + dir * span;
				wallHit = false;
			}

			var hits = Straight( pos, dir, span, width, hurt, skip );
			var stopped = false;
			var stop = default( Contact );
			var depth = 0;
			foreach ( var contact in hits )
			{
				var plate = PlateBlocks( contact.Body, dir, ricochets, contact.At );
				LatchOnto( bolt, contact.Body, contact.At, depth, ricochets, hop, dir );
				hurt.Add( contact.Body );
				if ( plate )
				{
					stopped = true;
					stop = contact;
					end = contact.At;
					break;
				}

				line.Add( contact );
				arcRico = ricochets;
				depth++;
				if ( pierceLeft <= 0 )
				{
					stopped = true;
					stop = contact;
					end = contact.At;
					break;
				}

				pierceLeft--;
			}

			if ( (end - pos).Length < 1f && hop > 0 )
				break;

			var path = LightningPath.Bolt( pos, end, rank, seed + bolt * 31 + hop * 17 );
			if ( path.Count == 0 )
				break;

			Join( main, path );
			if ( !stopped )
				Graze( bolt, path, hurt, line, ricochets, hop, dir, ref pierceLeft );

			if ( stopped )
			{
				if ( !ReflectBody( stop, dir, width, ref pos, ref dir, ref budget, ref bouncesLeft, ref ricochets ) )
					break;

				skipBody = stop.Body;
				if ( main.Count == 0 || (main[^1] - pos).LengthSquared > 4f )
					main.Add( pos );
				continue;
			}

			if ( !wallHit )
				break;

			TouchWall( wall, dir );
			if ( !ReflectWall( wall, ref pos, ref dir, ref budget, ref bouncesLeft, ref ricochets ) )
				break;
		}

		if ( main.Count >= 2 )
			bolts.Add( main );

		var tip = main.Count > 0 ? main[^1] : origin;
		if ( markSplash )
		{
			splashAt = line.Count > 0 ? line[0].At : tip;
			splashLive = recipe.Splash > 1f;
		}

		if ( line.Count > 0 )
			Jump( line, hurt, bolt, rank, seed, bolts, arcRico );
	}

	bool ReflectBody( Contact stop, Vector2 incoming, float width, ref Vector2 pos, ref Vector2 dir, ref float budget, ref int bouncesLeft, ref int ricochets )
	{
		if ( bouncesLeft <= 0 || !stop.Body.IsValid() )
			return false;

		var travel = MathF.Max( 0f, ArenaGeometry.Dot( stop.At - pos, dir ) );
		var normal = SurfaceNormal( stop.At, stop.Body.Flat, incoming );
		var reflected = ArenaGeometry.Reflect( incoming, normal ).Normal;
		if ( reflected.Length < 0.01f )
			return false;

		bouncesLeft--;
		ricochets++;
		budget -= MathF.Max( travel, 1f );
		if ( budget <= 1f )
			return false;

		pos = stop.Body.Flat + normal * (stop.Body.Radius + width + 6f);
		dir = reflected;
		return true;
	}

	bool ReflectWall( ArenaHit wall, ref Vector2 pos, ref Vector2 dir, ref float budget, ref int bouncesLeft, ref int ricochets )
	{
		if ( bouncesLeft <= 0 || wall.Distance < 1f )
			return false;

		var reflected = ArenaGeometry.Reflect( dir, wall.Normal ).Normal;
		if ( reflected.Length < 0.01f )
			return false;

		bouncesLeft--;
		ricochets++;
		budget -= MathF.Max( wall.Distance, 1f );
		if ( budget <= 1f )
			return false;

		pos = wall.Position + reflected * 2f;
		dir = reflected;
		return true;
	}

	void TouchWall( ArenaHit wall, Vector2 incoming )
	{
		if ( !loop.Arena.IsValid() )
			return;

		if ( wall.Kind == WallKind.Panel )
			loop.Arena.StrikeBoard( wall.WallIndex, wall.Position, wall.Normal, 0f, false );
		else if ( wall.Kind == WallKind.Spin )
			loop.Arena.PushSpinner( wall.WallIndex, wall.Position, incoming );
	}

	static void Join( List<Vector2> into, List<Vector2> leg )
	{
		if ( leg is null || leg.Count == 0 )
			return;

		var i = 0;
		if ( into.Count > 0 && (into[^1] - leg[0]).LengthSquared < 4f )
			i = 1;

		for ( ; i < leg.Count; i++ )
			into.Add( leg[i] );
	}

	List<Contact> Straight( Vector2 from, Vector2 dir, float length, float width, HashSet<Enemy> hurt, Enemy skip )
	{
		var found = new List<Contact>();
		if ( !loop.IsValid() || length < 1f || dir.Length < 0.01f )
			return found;

		foreach ( var candidate in loop.Enemies )
		{
			if ( !candidate.IsValid() || !candidate.Alive || hurt.Contains( candidate ) || candidate == skip )
				continue;

			var reach = width + candidate.Radius;
			var rel = candidate.Flat - from;
			var along = ArenaGeometry.Dot( rel, dir );
			var perp = (rel - dir * along).Length;
			if ( perp > reach )
				continue;

			var offset = MathF.Sqrt( MathF.Max( 0f, reach * reach - perp * perp ) );
			var entry = along - offset;
			if ( entry < 0f )
			{
				if ( along + offset < 0f )
					continue;
				entry = 0f;
			}

			if ( entry > length )
				continue;

			found.Add( new Contact { Body = candidate, At = from + dir * entry, Dist = entry } );
		}

		found.Sort( ( a, b ) => a.Dist.CompareTo( b.Dist ) );
		return found;
	}

	static Vector2 SurfaceNormal( Vector2 at, Vector2 center, Vector2 incoming )
	{
		var normal = at - center;
		if ( normal.Length < 0.01f )
			normal = -incoming;
		else
			normal = normal.Normal;

		if ( ArenaGeometry.Dot( normal, incoming ) > 0f )
			normal = -normal;

		return normal;
	}

	bool PlateBlocks( Enemy body, Vector2 incoming, int ricochets, Vector2 at )
	{
		if ( !body.IsValid() || (body.Kind != EnemyKind.Shield && body.Kind != EnemyKind.Shardguard) )
			return false;

		return body.BlocksFrom( incoming, null, ricochets > 0, at, recipe.BeamShunt );
	}

	void LatchOnto( int bolt, Enemy body, Vector2 at, int depth, int ricochets, int hop, Vector2 incoming )
	{
		latches.Add( new Latch
		{
			Body = body,
			At = at,
			Bolt = bolt,
			Depth = depth,
			Ricochets = ricochets,
			Segment = hop,
			Incoming = incoming
		} );
	}

	void Graze( int bolt, List<Vector2> path, HashSet<Enemy> hurt, List<Contact> line, int ricochets, int hop, Vector2 incoming, ref int pierceLeft )
	{
		if ( path is null || path.Count < 2 || !loop.IsValid() )
			return;

		var width = MathF.Max( 8f, recipe.BeamWidth );
		for ( var i = 1; i < path.Count; i++ )
		{
			var a = path[i - 1];
			var b = path[i];
			graze.Clear();
			foreach ( var candidate in loop.Enemies )
			{
				if ( !candidate.IsValid() || !candidate.Alive || hurt.Contains( candidate ) )
					continue;

				if ( RoundCombat.PointSegment( candidate.Flat, a, b ) > width + candidate.Radius )
					continue;

				graze.Add( new Contact
				{
					Body = candidate,
					At = candidate.Flat,
					Dist = ArenaGeometry.Dot( candidate.Flat - a, b - a )
				} );
			}

			graze.Sort( ( p, q ) => p.Dist.CompareTo( q.Dist ) );
			var cut = false;
			foreach ( var contact in graze )
			{
				LatchOnto( bolt, contact.Body, contact.At, 0, ricochets, hop, incoming );
				hurt.Add( contact.Body );
				if ( PlateBlocks( contact.Body, incoming, ricochets, contact.At ) )
				{
					cut = true;
					break;
				}

				line.Add( contact );
				if ( pierceLeft <= 0 )
				{
					cut = true;
					break;
				}

				pierceLeft--;
			}

			if ( cut )
				break;
		}
	}

	void Strike()
	{
		if ( ticksLeft <= 0 || RealTime.Now < nextTick )
			return;

		var count = Math.Max( 1, recipe.Count );
		var shielded = new Dictionary<int, int>();
		var cracked = new HashSet<(int Bolt, Enemy Body)>();
		var zaps = new Dictionary<Enemy, Zap>();
		Enemy nearest = null;
		var nearestDist = float.MaxValue;
		Vector2 nearestAt = default;

		foreach ( var latch in latches )
		{
			var enemy = latch.Body;
			if ( !enemy.IsValid() || !enemy.Alive )
				continue;

			if ( shielded.TryGetValue( latch.Bolt, out var blockedSeg ) && blockedSeg == latch.Segment && latch.Depth > 0 )
				continue;

			var incoming = latch.Incoming;
			if ( incoming.LengthSquared < 0.0001f )
				incoming = aimDir;
			else
				incoming = incoming.Normal;

			if ( PlateBlocks( enemy, incoming, latch.Ricochets, latch.At ) )
			{
				if ( cracked.Add( (latch.Bolt, enemy) ) )
				{
					var chip = RoundInventory.PelletShare( Math.Max( 1, recipe.Damage ), latch.Bolt, count );
					enemy.SoakPlate( chip, loop.Geometry.ToPlayWorld( latch.At ), -incoming );
				}

				shielded[latch.Bolt] = latch.Segment;
				continue;
			}

			if ( !zaps.TryGetValue( enemy, out var zap ) )
			{
				zap = new Zap();
				zaps[enemy] = zap;
			}

			zap.Bolts.Add( latch.Bolt );
			if ( latch.Depth > zap.Depth )
				zap.Depth = latch.Depth;
			if ( latch.Ricochets > zap.Ricochets )
				zap.Ricochets = latch.Ricochets;

			var dist = (latch.At - origin).Length;
			if ( dist < zap.Dist )
			{
				zap.Dist = dist;
				zap.At = latch.At;
			}
		}

		foreach ( var pair in zaps )
		{
			var enemy = pair.Key;
			var zap = pair.Value;
			var bolts = zap.Bolts.Count;
			if ( !enemy.IsValid() || !enemy.Alive || bolts <= 0 )
				continue;

			sear.TryGetValue( enemy, out var prior );
			var damage = RoundInventory.PelletShare( Math.Max( 1, recipe.Damage ), Lowest( zap.Bolts ), count );
			if ( recipe.BeamSear && prior > 0 )
				damage += 1;
			if ( recipe.RampPierce )
				damage += zap.Depth;
			if ( recipe.BounceDamage > 0 && zap.Ricochets > 0 )
				damage += zap.Ricochets * recipe.BounceDamage;

			enemy.Damage( damage, 0f, 1f );
			zap.Next = prior + 1;
			if ( zap.Dist < nearestDist )
			{
				nearestDist = zap.Dist;
				nearest = enemy;
				nearestAt = zap.At;
			}
		}

		sear.Clear();
		foreach ( var pair in zaps )
		{
			if ( pair.Value.Next > 0 )
				sear[pair.Key] = pair.Value.Next;
		}

		ticksLeft--;
		shape++;
		nextTick = RealTime.Now + MathF.Max( 0.05f, recipe.BeamTick );

		if ( recipe.Splash > 1f && nearest.IsValid() )
			RoundCombat.Blast( loop, nearestAt, recipe.Splash, Math.Max( 1, recipe.SplashDamage ), null, ShotColors.Player, recipe.FriendlySplash );
	}

	void Jump( List<Contact> line, HashSet<Enemy> hurt, int bolt, int rank, int seed, List<List<Vector2>> drawn, int ricochets )
	{
		var jumps = (int)recipe.BeamArc;
		if ( jumps <= 0 )
			return;

		var roots = new List<Enemy>( line.Count );
		foreach ( var contact in line )
		{
			if ( contact.Body.IsValid() && contact.Body.Alive )
				roots.Add( contact.Body );
		}

		if ( roots.Count == 0 )
			return;

		var single = new List<Enemy>( 1 );
		Enemy tip = null;
		for ( var hop = 0; hop < jumps; hop++ )
		{
			var sources = roots;
			if ( hop > 0 )
			{
				if ( !tip.IsValid() || !tip.Alive )
					return;

				single.Clear();
				single.Add( tip );
				sources = single;
			}

			if ( !Nearest( sources, hurt, out var from, out var pick ) )
				return;

			var incoming = pick.Flat - from.Flat;
			incoming = incoming.Length > 0.01f ? incoming.Normal : aimDir;
			hurt.Add( pick );
			latches.Add( new Latch
			{
				Body = pick,
				At = pick.Flat,
				Bolt = bolt,
				Ricochets = ricochets,
				Segment = 32 + hop,
				Incoming = incoming
			} );
			drawn.Add( LightningPath.Bolt( Edge( from, pick.Flat ), Edge( pick, from.Flat ), rank, seed + 90 + bolt * 13 + hop * 17 ) );

			if ( pick.BlocksFrom( incoming, null, ricochets > 0, pick.Flat, recipe.BeamShunt ) )
				return;

			tip = pick;
		}
	}

	bool Nearest( List<Enemy> sources, HashSet<Enemy> hurt, out Enemy from, out Enemy pick )
	{
		from = null;
		pick = null;
		var best = float.MaxValue;
		foreach ( var body in sources )
		{
			if ( !body.IsValid() || !body.Alive )
				continue;

			foreach ( var candidate in loop.Enemies )
			{
				if ( !candidate.IsValid() || !candidate.Alive || hurt.Contains( candidate ) || candidate == body )
					continue;

				var dist = (candidate.Flat - body.Flat).Length;
				var gap = dist - body.Radius - candidate.Radius;
				if ( gap > ArcReach || dist >= best )
					continue;

				best = dist;
				from = body;
				pick = candidate;
			}
		}

		return pick.IsValid();
	}

	static Vector2 Edge( Enemy body, Vector2 toward )
	{
		var dir = toward - body.Flat;
		if ( dir.Length < 1f )
			return body.Flat;

		return body.Flat + dir.Normal * MathF.Max( 0f, body.Radius - 4f );
	}

	void Draw( List<List<Vector2>> bolts, int rank )
	{
		var wave = MathF.Abs( MathF.Sin( RealTime.Now * (14f + rank * 5f) ) );
		var pulse = 0.2f + 0.8f * wave;
		var charge = tickBudget <= 1 ? 0f : (tickBudget - Math.Max( ticksLeft, 1 )) / (float)(tickBudget - 1);
		var hue = Color.Lerp( ChargeFull, ChargeEmpty, charge );
		var core = hue * pulse;
		var glow = hue * (0.15f + pulse * 0.85f);
		var girth = MathF.Max( 1f, recipe.BeamWidth / 8f );
		var width = (rank >= 3 ? 9f : rank >= 2 ? 7f : 5f) * (0.45f + wave) * girth;

		while ( lines.Count < bolts.Count )
		{
			var go = Scene.CreateObject();
			go.Name = "Bolt Ray";
			go.Parent = GameObject;
			var line = go.AddComponent<PolyLine>();
			line.HeadTint = core;
			line.TailTint = glow;
			line.HeadWidth = width;
			line.TailWidth = 2.5f;
			line.Apply();
			lines.Add( line );
		}

		for ( var i = 0; i < lines.Count; i++ )
		{
			if ( i >= bolts.Count )
			{
				lines[i].Clear();
				continue;
			}

			var world = new List<Vector3>( bolts[i].Count );
			foreach ( var point in bolts[i] )
				world.Add( loop.Geometry.ToPlayWorld( point ) );

			lines[i].HeadTint = core;
			lines[i].TailTint = glow;
			lines[i].HeadWidth = width;
			lines[i].TailWidth = (rank >= 2 ? 3f : 2.2f) * (0.45f + wave) * girth;
			lines[i].Apply();
			lines[i].SetPoints( world );
		}
	}

	void PaintSplash()
	{
		if ( !GraphicsProfile.SplashRings || !splashLive || loop?.Geometry is null )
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

		var tint = RoundCombat.RingTint( recipe.FriendlySplash );
		splashRing.HeadTint = tint;
		splashRing.TailTint = tint * 0.35f;
		splashRing.HeadWidth = 3.5f;
		splashRing.TailWidth = 3.5f;
		splashRing.Apply();
		splashRing.SetPoints( RoundCombat.Circle( loop.Geometry, splashAt, recipe.Splash, 8 ) );
	}

	public static Vector2 Reach( GameLoop loop, ArenaGeometry geometry, Vector2 origin, Vector2 heading, float range, float width )
	{
		if ( range <= 1f || heading.Length <= 0.01f )
			return origin;

		var dir = heading.Normal;
		var end = origin + dir * range;
		if ( geometry is not null && geometry.TraceRay( origin, dir, range, out var hit ) )
			end = hit.Position;

		return FirstBody( loop, origin, end, width, out _ );
	}

	static Vector2 FirstBody( GameLoop loop, Vector2 from, Vector2 to, float width, out Enemy enemy )
	{
		enemy = null;
		var span = to - from;
		var length = span.Length;
		if ( !loop.IsValid() || length < 1f )
			return to;

		var dir = span / length;
		var best = length;
		var at = to;
		foreach ( var candidate in loop.Enemies )
		{
			if ( !candidate.IsValid() || !candidate.Alive )
				continue;

			var reach = width + candidate.Radius;
			var rel = candidate.Flat - from;
			var along = ArenaGeometry.Dot( rel, dir );
			var perp = (rel - dir * along).Length;
			if ( perp > reach )
				continue;

			var offset = MathF.Sqrt( MathF.Max( 0f, reach * reach - perp * perp ) );
			var entry = along - offset;
			if ( entry < 0f )
			{
				if ( along + offset < 0f )
					continue;
				entry = 0f;
			}

			if ( entry > length || entry >= best )
				continue;

			best = entry;
			enemy = candidate;
			at = from + dir * entry;
		}

		return enemy.IsValid() ? at : to;
	}

	static int Lowest( HashSet<int> bolts )
	{
		var index = int.MaxValue;
		foreach ( var bolt in bolts )
		{
			if ( bolt < index )
				index = bolt;
		}

		return index == int.MaxValue ? 0 : index;
	}

	sealed class Zap
	{
		public readonly HashSet<int> Bolts = new();
		public int Depth;
		public int Ricochets;
		public float Dist = float.MaxValue;
		public Vector2 At;
		public int Next;
	}

	struct Latch
	{
		public Enemy Body;
		public Vector2 At;
		public int Bolt;
		public int Depth;
		public int Ricochets;
		public int Segment;
		public Vector2 Incoming;
	}

	struct Contact
	{
		public Enemy Body;
		public Vector2 At;
		public float Dist;
	}
}

public static class LightningPath
{
	public static List<Vector2> Bolt( Vector2 from, Vector2 to, int rank, int seed )
	{
		rank = Math.Clamp( rank, 1, 3 );
		var steps = rank <= 1 ? 7 : rank == 2 ? 11 : 15;
		var amp = rank <= 1 ? 18f : rank == 2 ? 30f : 44f;
		return Jag( from, to, seed, steps, amp );
	}

	public static List<Vector2> Jag( Vector2 from, Vector2 to, int seed, int steps, float amp )
	{
		steps = Math.Max( 3, steps );
		var points = new List<Vector2>( steps );
		var span = to - from;
		var len = span.Length;
		if ( len < 4f )
		{
			points.Add( from );
			points.Add( to );
			return points;
		}

		var dir = span / len;
		var perp = new Vector2( -dir.y, dir.x );
		points.Add( from );
		for ( var i = 1; i < steps - 1; i++ )
		{
			var t = i / (float)(steps - 1);
			var fall = 1f - MathF.Abs( t * 2f - 1f );
			var unit = (Hash( seed, i ) % 1000) / 500f - 1f;
			points.Add( from + dir * (len * t) + perp * (unit * amp * MathF.Max( 0.18f, fall )) );
		}

		points.Add( to );
		return points;
	}

	static int Hash( int seed, int salt )
	{
		var n = seed * 16777619 ^ salt * 374761393;
		n = (n ^ (n >> 13)) * 1274126177;
		return n & 0x7fffffff;
	}
}
