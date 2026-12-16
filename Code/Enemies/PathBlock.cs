namespace LoopedLoaded;

// Obstacle planted on the lane by a Blocker enemy. It uses models/barrier.vmdl, narrow along the lane
// so one dash from the standstill point carries the player past it. It is not an enemy: it never hurts the player,
// never shows up in GameLoop.Enemies, and outlives the enemy that planted it.
public sealed class PathBlock : Component
{
	public static float Along { get { Measure(); return along * GameScale; } }
	public static float Across { get { Measure(); return across * GameScale; } }
	public static float Height { get { Measure(); return height * GameScale; } }
	const string ModelPath = "models/barrier.vmdl";
	const float GameScale = 2f;
	const float FallbackAlong = 64f;
	const float FallbackAcross = 72f;
	const float FallbackHeight = 140f;

	static float along = FallbackAlong;
	static float across = FallbackAcross;
	static float height = FallbackHeight;
	static Rotation align = Rotation.Identity;
	static Vector3 anchor;
	static bool shaped;

	static readonly Color Tint = Color.White;

	public float TravelMark { get; private set; }
	public float Angle { get; private set; }
	public Vector2 Flat { get; private set; }
	public Enemy Owner { get; set; }

	GameLoop loop;
	Vector2 tangent;
	Vector2 normal;

	// travelMark is an absolute RingRunner.TravelledArc value; the block stands on the lane at that point.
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

		var facing = Blocks.FlatFacing( block.tangent );
		var model = Model.Load( ModelPath );
		Measure();
		if ( shaped )
		{
			var mesh = loop.Scene.CreateObject();
			mesh.Name = "Barrier";
			mesh.Parent = go;
			var rot = facing * align;
			mesh.WorldRotation = rot;
			mesh.LocalScale = Vector3.One * GameScale;
			mesh.WorldPosition = new Vector3( block.Flat.x, block.Flat.y, 0f ) - rot * (anchor * GameScale);

			var renderer = mesh.AddComponent<ModelRenderer>();
			renderer.Model = model;
			renderer.Tint = Tint;
			renderer.RenderType = ModelRenderer.ShadowRenderType.On;
		}
		else
		{
			var center = new Vector3( block.Flat.x, block.Flat.y, Height * 0.5f );
			Blocks.SpawnBox( go, "Cube", center, facing, new Vector3( Along, Across, Height ), Tint );
		}

		go.WorldPosition = Vector3.Zero;
		loop.PathBlocks.Add( block );
		return block;
	}

	// Lane angle of an absolute travelled-arc mark, given where the runner is now.
	public static float AngleAt( RingRunner runner, float travelMark )
		=> runner.Angle - (travelMark - runner.TravelledArc) / runner.Radius;

	// Distance along the lane (travelled arc) at which a body of the given radius first touches / has fully cleared the block.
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

	// A dash that finished inside a block is carried to the far face (or back to the near face for a back dash).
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

	// First block touched by a round of the given radius travelling a -> b, with the distance to first contact.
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

	// Any shot that does damage breaks the block at once. Dashing past it does not.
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

	static void Measure()
	{
		if ( shaped )
			return;

		var model = Model.Load( ModelPath );
		var bounds = model.IsValid() ? model.Bounds : default;
		if ( !model.IsValid() || model.IsError || bounds.Size.Length < 0.01f )
			return;

		var up = UpAxis( bounds, out var upSign );
		Split( bounds.Size, up, out var alongAxis, out var acrossAxis );
		align = Rotation.LookAt( Unit( alongAxis, 1f ), Unit( up, upSign ) ).Inverse;
		along = Comp( bounds.Size, alongAxis );
		across = Comp( bounds.Size, acrossAxis );
		height = Comp( bounds.Size, up );
		var floor = upSign > 0f ? Comp( bounds.Mins, up ) : Comp( bounds.Maxs, up );
		anchor = Set( bounds.Center, up, floor );
		shaped = true;
	}

	static int UpAxis( BBox bounds, out float sign )
	{
		var best = 2;
		var bestScore = float.NegativeInfinity;
		sign = 1f;
		for ( var i = 0; i < 3; i++ )
		{
			var min = Comp( bounds.Mins, i );
			var max = Comp( bounds.Maxs, i );
			var size = max - min;
			if ( size < 0.001f )
				continue;

			var mid = (min + max) * 0.5f / size;
			var low = -MathF.Abs( min ) / size + mid;
			var high = -MathF.Abs( max ) / size - mid;
			if ( low > bestScore )
			{
				bestScore = low;
				best = i;
				sign = 1f;
			}

			if ( high > bestScore )
			{
				bestScore = high;
				best = i;
				sign = -1f;
			}
		}

		return best;
	}

	static void Split( Vector3 size, int up, out int alongAxis, out int acrossAxis )
	{
		var first = -1;
		var second = -1;
		for ( var i = 0; i < 3; i++ )
		{
			if ( i == up )
				continue;

			if ( first < 0 )
				first = i;
			else
				second = i;
		}

		if ( Comp( size, first ) <= Comp( size, second ) )
		{
			alongAxis = first;
			acrossAxis = second;
		}
		else
		{
			alongAxis = second;
			acrossAxis = first;
		}
	}

	static float Comp( Vector3 v, int axis )
	{
		if ( axis == 0 )
			return v.x;
		if ( axis == 1 )
			return v.y;
		return v.z;
	}

	static Vector3 Unit( int axis, float sign )
	{
		if ( axis == 0 )
			return Vector3.Forward * sign;
		if ( axis == 1 )
			return Vector3.Left * sign;
		return Vector3.Up * sign;
	}

	static Vector3 Set( Vector3 v, int axis, float value )
	{
		if ( axis == 0 )
			return new Vector3( value, v.y, v.z );
		if ( axis == 1 )
			return new Vector3( v.x, value, v.z );
		return new Vector3( v.x, v.y, value );
	}
}
