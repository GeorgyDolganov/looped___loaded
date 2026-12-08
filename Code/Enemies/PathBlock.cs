namespace LoopedLoaded;

// Obstacle planted on the lane by a Blocker enemy. Placeholder look: a plain white cube, narrow along the lane
// so one dash from the standstill point carries the player past it. It is not an enemy: it never hurts the player,
// never shows up in GameLoop.Enemies, and outlives the enemy that planted it.
public sealed class PathBlock : Component
{
	public const float Along = 64f;
	public const float Across = 72f;
	public const float Height = 140f;

	static readonly Color Tint = Color.White;

	public float TravelMark { get; private set; }
	public float Angle { get; private set; }
	public Vector2 Flat { get; private set; }
	public Enemy Owner { get; set; }

	GameLoop loop;
	Vector2 tangent;
	Vector2 normal;

	// travelMark is an absolute RingRunner.TravelledArc value; the cube stands on the lane at that point.
	public static PathBlock Spawn( GameLoop loop, float travelMark, Enemy owner )
	{
		if ( !loop.IsValid() || !loop.Runner.IsValid() || !loop.Scene.IsValid() )
			return null;

		var runner = loop.Runner;
		var go = loop.Scene.CreateObject();
		go.Name = "Path Block";

		var block = go.AddComponent<PathBlock>();
		block.loop = loop;
		block.Owner = owner;
		block.TravelMark = travelMark;
		block.Angle = AngleAt( runner, travelMark );
		block.normal = ArenaGeometry.FromAngle( block.Angle );
		block.tangent = new Vector2( MathF.Sin( block.Angle ), -MathF.Cos( block.Angle ) );
		block.Flat = block.normal * runner.Radius;

		Blocks.SpawnBox( go, "Cube",
			new Vector3( block.Flat.x, block.Flat.y, Height * 0.5f ),
			Blocks.FlatFacing( block.tangent ),
			new Vector3( Along, Across, Height ),
			Tint );

		go.WorldPosition = Vector3.Zero;
		loop.PathBlocks.Add( block );
		return block;
	}

	// Lane angle of an absolute travelled-arc mark, given where the runner is now.
	public static float AngleAt( RingRunner runner, float travelMark )
		=> runner.Angle - (travelMark - runner.TravelledArc) / runner.Radius;

	// Distance along the lane (travelled arc) at which a body of the given radius first touches / has fully cleared the cube.
	public float NearEdge( float reach ) => TravelMark - Along * 0.5f - reach;
	public float FarEdge( float reach ) => TravelMark + Along * 0.5f + reach;

	// Walking step: cut the forward arc so the runner stops at the near face. Dashes are not routed through here.
	public static float Clamp( GameLoop loop, float travelled, float arc, float reach, out bool blocked )
	{
		blocked = false;
		if ( arc <= 0f || !loop.IsValid() )
			return arc;

		var allowed = arc;
		foreach ( var block in loop.PathBlocks )
		{
			if ( !block.IsValid() )
				continue;

			var near = block.NearEdge( reach );
			if ( travelled > near + 0.01f )
				continue;

			var room = MathF.Max( 0f, near - travelled );
			if ( room < allowed )
			{
				allowed = room;
				blocked = true;
			}
		}

		return allowed;
	}

	// A dash that finished inside a cube is carried to the far face (or back to the near face for a back dash).
	public static float Carry( GameLoop loop, float travelled, bool forward, float reach )
	{
		if ( !loop.IsValid() )
			return 0f;

		foreach ( var block in loop.PathBlocks )
		{
			if ( !block.IsValid() )
				continue;

			var near = block.NearEdge( reach );
			var far = block.FarEdge( reach );
			if ( travelled <= near + 0.01f || travelled >= far - 0.01f )
				continue;

			return forward ? far - travelled : near - travelled;
		}

		return 0f;
	}

	// First cube touched by a round of the given radius travelling a -> b, with the distance to first contact.
	public static PathBlock Nearest( GameLoop loop, Vector2 a, Vector2 b, float radius, out float distance )
	{
		distance = 0f;
		if ( !loop.IsValid() || loop.PathBlocks.Count == 0 )
			return null;

		PathBlock best = null;
		var bestAt = 2f;
		foreach ( var block in loop.PathBlocks )
		{
			if ( !block.IsValid() || !block.Crosses( a, b, radius, out var at ) || at >= bestAt )
				continue;

			best = block;
			bestAt = at;
		}

		if ( best is not null )
			distance = bestAt * (b - a).Length;

		return best;
	}

	public bool Crosses( Vector2 a, Vector2 b, float radius, out float at )
	{
		at = 0f;
		var da = a - Flat;
		var db = b - Flat;
		var startX = ArenaGeometry.Dot( da, tangent );
		var startY = ArenaGeometry.Dot( da, normal );
		var deltaX = ArenaGeometry.Dot( db, tangent ) - startX;
		var deltaY = ArenaGeometry.Dot( db, normal ) - startY;
		var enter = 0f;
		var leave = 1f;
		if ( !Slab( startX, deltaX, Along * 0.5f + radius, ref enter, ref leave ) )
			return false;

		if ( !Slab( startY, deltaY, Across * 0.5f + radius, ref enter, ref leave ) )
			return false;

		at = enter;
		return true;
	}

	static bool Slab( float start, float delta, float half, ref float enter, ref float leave )
	{
		if ( MathF.Abs( delta ) < 0.0001f )
			return MathF.Abs( start ) <= half;

		var t0 = (-half - start) / delta;
		var t1 = (half - start) / delta;
		if ( t0 > t1 )
			(t0, t1) = (t1, t0);

		enter = MathF.Max( enter, t0 );
		leave = MathF.Min( leave, t1 );
		return enter <= leave;
	}

	// Any shot that does damage breaks the cube at once. Dashing past it does not.
	public void Break()
	{
		if ( !GameObject.IsValid() )
			return;

		var world = new Vector3( Flat.x, Flat.y, Height * 0.5f );
		ImpactFlash.Spawn( Scene, world, Tint, 1.6f );
		ArenaSounds.Crack( world );

		if ( loop.IsValid() )
			loop.PathBlocks.Remove( this );

		GameObject.Destroy();
	}

	protected override void OnDestroy()
	{
		if ( loop.IsValid() )
			loop.PathBlocks.Remove( this );
	}
}
