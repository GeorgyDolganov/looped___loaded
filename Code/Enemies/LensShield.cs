namespace LoopedLoaded;

public sealed class LensShield : Component
{
	const string ModelPath = "models/boss_shield.vmdl";
	const string MaterialPath = "materials/boss_shield/boss_shield.vmat";
	const string CutMaterialPath = "materials/boss_shield/boss_shield_cut.vmat";

	static readonly Color ShieldTint = new Color( 0.55f, 0.85f, 0.95f );
	static readonly Color CrackedTint = new Color( 0.95f, 0.98f, 1f );

	int hitsLeft = 2;
	float lastHit = -99f;

	const float FlashTime = 0.12f;

	GameLoop loop;
	GameObject visual;
	BoxCollider hull;
	Vector2 center;
	Vector2 along;
	float angle;
	float radius;
	float turn;
	float flashUntil = -99f;

	// turn: +1 orbits counter-clockwise, -1 clockwise, at a fixed speed from the boss config.
	public static LensShield Spawn( GameObject parent, GameLoop loop, float angle, float radius, float turn, float length, float thickness, float height )
	{
		var go = parent.Scene.CreateObject();
		go.Name = "Lens Shield";
		go.Parent = parent;

		var shield = go.AddComponent<LensShield>();
		shield.loop = loop;
		shield.angle = angle;
		shield.radius = radius;
		shield.turn = turn;
		shield.hitsLeft = Math.Max( 1, GameSettings.Boss.Lens.ShieldHits );
		shield.Place();

		var world = loop.Geometry.ToPlayWorld( shield.center );
		go.WorldPosition = world;
		go.WorldRotation = Blocks.FlatFacing( shield.along );

		var model = Model.Load( ModelPath );
		var bounds = model.IsValid() ? model.Bounds : default;
		var tilt = Rotation.FromYaw( 90f );
		const float scale = 0.01f;

		var meshObject = go.Scene.CreateObject();
		meshObject.Name = "Shield Mesh";
		meshObject.Parent = go;
		meshObject.LocalRotation = tilt;
		meshObject.LocalScale = new Vector3( scale, scale, scale );
		meshObject.LocalPosition = -(tilt * bounds.Center) * scale;

		var renderer = meshObject.AddComponent<ModelRenderer>();
		renderer.Model = model;
		renderer.MaterialOverride = Material.Load( MaterialPath );
		renderer.Tint = Color.White;
		Blocks.NoEnemyShadow( renderer );

		var collider = meshObject.AddComponent<BoxCollider>();
		collider.Center = bounds.Center;
		collider.Scale = bounds.Size;
		shield.hull = collider;
		shield.visual = meshObject;

		loop.Shields.Add( shield );
		return shield;
	}

	void Place()
	{
		var normal = ArenaGeometry.FromAngle( angle );
		center = normal * radius;
		along = new Vector2( -normal.y, normal.x );
	}

	protected override void OnUpdate()
	{
		PaintFlash();

		if ( !loop.IsValid() || loop.IsFrozen )
			return;

		var degrees = GameSettings.Boss.Lens.ShieldDegreesPerSecond;
		angle += turn * MathX.DegreeToRadian( degrees ) * RealTime.Delta;
		Place();

		GameObject.WorldPosition = loop.Geometry.ToPlayWorld( center );
		GameObject.WorldRotation = Blocks.FlatFacing( along );
	}

	// Nearest shield touched by something of the given radius travelling a -> b, with the distance to first contact.
	public static LensShield Nearest( GameLoop loop, Vector2 a, Vector2 b, float radius, out float distance )
	{
		distance = 0f;
		if ( !loop.IsValid() || loop.Shields.Count == 0 )
			return null;

		LensShield best = null;
		var bestAt = 2f;
		foreach ( var shield in loop.Shields )
		{
			if ( !shield.IsValid() || !shield.Crosses( a, b, radius, out var at ) || at >= bestAt )
				continue;

			best = shield;
			bestAt = at;
		}

		if ( best is not null )
			distance = bestAt * (b - a).Length;

		return best;
	}

	// True when a round of the given radius travelling a -> b touches this shield.
	public bool Crosses( Vector2 a, Vector2 b, float radius ) => Crosses( a, b, radius, out _ );

	public bool Crosses( Vector2 a, Vector2 b, float radius, out float at )
	{
		at = 0f;
		if ( !hull.IsValid() || !hull.GameObject.IsValid() )
			return false;

		var mesh = hull.GameObject;
		var scale = mesh.WorldScale;
		var height = mesh.WorldPosition.z;
		var localA = ToHull( mesh, new Vector3( a.x, a.y, height ), scale ) - hull.Center;
		var localB = ToHull( mesh, new Vector3( b.x, b.y, height ), scale ) - hull.Center;
		var pad = new Vector3( Divide( radius, scale.x ), Divide( radius, scale.y ), Divide( radius, scale.z ) );
		var half = hull.Scale * 0.5f + pad;
		var delta = localB - localA;
		var enter = 0f;
		var leave = 1f;
		if ( !Slab( localA.x, delta.x, half.x, ref enter, ref leave ) )
			return false;
		if ( !Slab( localA.y, delta.y, half.y, ref enter, ref leave ) )
			return false;
		if ( !Slab( localA.z, delta.z, half.z, ref enter, ref leave ) )
			return false;

		at = enter;
		return true;
	}

	static Vector3 ToHull( GameObject mesh, Vector3 world, Vector3 scale )
	{
		var local = mesh.WorldRotation.Inverse * (world - mesh.WorldPosition);
		return new Vector3( Divide( local.x, scale.x ), Divide( local.y, scale.y ), Divide( local.z, scale.z ) );
	}

	static float Divide( float value, float scale ) => MathF.Abs( scale ) > 0.00001f ? value / scale : 0f;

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

	// One hit on the shield. Breaks it once the configured number of hits has landed.
	// cooldown > 0 ignores hits that arrive sooner than that after the last one (for continuous beams).
	public void Hit( Vector3 at, Vector2 normal, float cooldown = 0f )
	{
		if ( !GameObject.IsValid() )
			return;

		if ( cooldown > 0f && RealTime.Now - lastHit < cooldown )
			return;

		lastHit = RealTime.Now;
		flashUntil = Time.Now + FlashTime;
		hitsLeft--;
		PaintFlash();

		if ( hitsLeft > 0 )
		{
			ImpactFlash.Spawn( Scene, at, CrackedTint, 0.7f );
			WallSparks.Spawn( Scene, at, normal, new Color( 1f, 0.78f, 0.42f ) );
			Flake( at, normal, 1 );
			ArenaSounds.Hit( at );

			var renderer = visual.IsValid() ? visual.GetComponent<ModelRenderer>() : null;
			if ( renderer.IsValid() )
				renderer.Tint = CrackedTint;
			return;
		}

		ImpactFlash.Spawn( Scene, at, ShieldTint, 1.2f );
		WallSparks.Spawn( Scene, at, normal, new Color( 1f, 0.86f, 0.55f ) );
		Flake( at, normal, 3 );
		ArenaSounds.Crack( at );

		if ( loop.IsValid() )
			loop.Shields.Remove( this );

		GameObject.Destroy();
	}

	Vertex[] sourceVerts;
	int[] sourceIndices;
	bool[] taken;
	int[][] neighbors;

	void Flake( Vector3 at, Vector2 normal, int count )
	{
		if ( !EnsureSource() )
			return;

		var away = normal.Length > 0.01f ? normal.Normal : Vector2.Right;
		var patch = TakeBite();
		if ( patch.Count > 0 )
			TossPatch( patch, away );

		if ( count > 1 )
		{
			var pieces = 0;
			while ( Remaining() > 0 && pieces < 8 )
			{
				var more = TakeBite();
				if ( more.Count == 0 )
					break;

				TossPatch( more, away );
				pieces++;
			}
		}

		if ( Remaining() > 0 )
			RebuildShield();
	}

	bool EnsureSource()
	{
		if ( sourceVerts is not null )
			return sourceVerts.Length > 0 && sourceIndices.Length >= 3;

		var renderer = visual.IsValid() ? visual.GetComponent<ModelRenderer>() : null;
		var model = renderer.IsValid() ? renderer.Model : null;
		if ( !model.IsValid() )
			return false;

		var loaded = model.GetVertices();
		var loadedIndices = model.GetIndices();
		if ( loaded is null || loadedIndices is null || loaded.Length == 0 || loadedIndices.Length < 3 )
			return false;

		var packed = new List<int>();
		for ( var i = 0; i + 2 < loadedIndices.Length; i += 3 )
		{
			var a = (int)loadedIndices[i];
			var b = (int)loadedIndices[i + 1];
			var c = (int)loadedIndices[i + 2];
			if ( a < 0 || b < 0 || c < 0 || a >= loaded.Length || b >= loaded.Length || c >= loaded.Length )
				continue;

			packed.Add( a );
			packed.Add( b );
			packed.Add( c );
		}

		if ( packed.Count < 3 )
			return false;

		sourceVerts = loaded;
		sourceIndices = packed.ToArray();

		var triangles = sourceIndices.Length / 3;
		taken = new bool[triangles];
		neighbors = new int[triangles][];
		var edges = new Dictionary<long, int>();
		var lists = new List<int>[triangles];
		for ( var tri = 0; tri < triangles; tri++ )
		{
			lists[tri] = new List<int>( 3 );
			for ( var edge = 0; edge < 3; edge++ )
			{
				var a = Weld( sourceVerts[sourceIndices[tri * 3 + edge]].Position );
				var b = Weld( sourceVerts[sourceIndices[tri * 3 + (edge + 1) % 3]].Position );
				if ( a > b )
					(a, b) = (b, a);

				var key = (a << 32) ^ b;
				if ( edges.TryGetValue( key, out var other ) )
				{
					lists[tri].Add( other );
					lists[other].Add( tri );
					edges.Remove( key );
				}
				else
				{
					edges[key] = tri;
				}
			}
		}

		for ( var tri = 0; tri < triangles; tri++ )
			neighbors[tri] = lists[tri].ToArray();

		return true;
	}

	List<int> TakeBite()
	{
		var patch = new List<int>();
		var seed = RandomRemaining();
		if ( seed < 0 )
			return patch;

		var budget = Math.Max( 1, Remaining() / 4 );
		var origin = TriangleCenter( seed );
		var stretch = new Vector3( Game.Random.Float( 0.35f, 2.4f ), Game.Random.Float( 0.35f, 2.4f ), Game.Random.Float( 0.35f, 2.4f ) );
		var spin = Rotation.FromAxis( Vector3.Up, Game.Random.Float( 0f, 360f ) ) * Rotation.FromAxis( Vector3.Right, Game.Random.Float( 0f, 360f ) );
		var scores = new float[taken.Length];
		for ( var i = 0; i < scores.Length; i++ )
			scores[i] = float.MaxValue;

		var pending = new List<int> { seed };
		scores[seed] = 0f;
		while ( pending.Count > 0 && patch.Count < budget )
		{
			var best = 0;
			for ( var i = 1; i < pending.Count; i++ )
			{
				if ( scores[pending[i]] < scores[pending[best]] )
					best = i;
			}

			var tri = pending[best];
			pending.RemoveAt( best );
			if ( taken[tri] )
				continue;

			taken[tri] = true;
			patch.Add( tri );
			foreach ( var next in neighbors[tri] )
			{
				if ( taken[next] || scores[next] < float.MaxValue )
					continue;

				var offset = spin * (TriangleCenter( next ) - origin);
				var scaled = new Vector3( offset.x / stretch.x, offset.y / stretch.y, offset.z / stretch.z );
				scores[next] = scaled.Length * Game.Random.Float( 0.4f, 1.8f );
				pending.Add( next );
			}
		}

		return patch;
	}

	int RandomRemaining()
	{
		var count = Remaining();
		if ( count == 0 )
			return -1;

		var pick = Game.Random.Int( 0, count - 1 );
		for ( var tri = 0; tri < taken.Length; tri++ )
		{
			if ( taken[tri] )
				continue;

			if ( pick-- == 0 )
				return tri;
		}

		return -1;
	}

	static long Weld( Vector3 position )
	{
		var x = (long)MathF.Round( position.x * 100f );
		var y = (long)MathF.Round( position.y * 100f );
		var z = (long)MathF.Round( position.z * 100f );
		return (x * 73856093) ^ (y * 19349663) ^ (z * 83492791);
	}

	void TossPatch( List<int> triangles, Vector2 away )
	{
		var origin = Vector3.Zero;
		var corners = 0;
		foreach ( var tri in triangles )
		{
			for ( var corner = 0; corner < 3; corner++ )
			{
				origin += ToWorld( sourceVerts[sourceIndices[tri * 3 + corner]].Position );
				corners++;
			}
		}

		if ( corners == 0 )
			return;

		origin /= corners;
		var piece = BuildMesh( triangles, origin, true );
		if ( !piece.IsValid() )
			return;

		ShieldShard.Toss( Scene, origin, away, piece );
	}

	void RebuildShield()
	{
		var left = new List<int>();
		for ( var tri = 0; tri < taken.Length; tri++ )
		{
			if ( !taken[tri] )
				left.Add( tri );
		}

		var renderer = visual.IsValid() ? visual.GetComponent<ModelRenderer>() : null;
		if ( !renderer.IsValid() )
			return;

		if ( left.Count == 0 )
		{
			renderer.Enabled = false;
			return;
		}

		var piece = BuildMesh( left, default, false );
		if ( piece.IsValid() )
		{
			renderer.Model = piece;
			renderer.MaterialOverride = null;
		}

		if ( !hull.IsValid() )
			return;

		var mins = new Vector3( float.MaxValue, float.MaxValue, float.MaxValue );
		var maxs = new Vector3( float.MinValue, float.MinValue, float.MinValue );
		foreach ( var tri in left )
		{
			for ( var corner = 0; corner < 3; corner++ )
			{
				var position = sourceVerts[sourceIndices[tri * 3 + corner]].Position;
				mins = new Vector3( MathF.Min( mins.x, position.x ), MathF.Min( mins.y, position.y ), MathF.Min( mins.z, position.z ) );
				maxs = new Vector3( MathF.Max( maxs.x, position.x ), MathF.Max( maxs.y, position.y ), MathF.Max( maxs.z, position.z ) );
			}
		}

		hull.Center = (mins + maxs) * 0.5f;
		hull.Scale = maxs - mins;
	}

	Model BuildMesh( List<int> triangles, Vector3 origin, bool worldSpace )
	{
		var vertices = new List<Vertex>();
		var indices = new List<int>();
		var remap = new Dictionary<int, int>();
		var mins = new Vector3( float.MaxValue, float.MaxValue, float.MaxValue );
		var maxs = new Vector3( float.MinValue, float.MinValue, float.MinValue );
		foreach ( var tri in triangles )
		{
			var corners = new int[3];
			var valid = true;
			for ( var corner = 0; corner < 3; corner++ )
			{
				var index = sourceIndices[tri * 3 + corner];
				if ( index < 0 || index >= sourceVerts.Length )
				{
					valid = false;
					break;
				}

				corners[corner] = index;
			}

			if ( !valid )
				continue;

			for ( var corner = 0; corner < 3; corner++ )
			{
				var index = corners[corner];
				if ( !remap.TryGetValue( index, out var packed ) )
				{
					var vertex = sourceVerts[index];
					if ( worldSpace )
					{
						vertex.Position = ToWorld( vertex.Position ) - origin;
						vertex.Normal = (visual.WorldRotation * vertex.Normal).Normal;
					}

					packed = vertices.Count;
					vertices.Add( vertex );
					remap[index] = packed;
					var position = vertex.Position;
					mins = new Vector3( MathF.Min( mins.x, position.x ), MathF.Min( mins.y, position.y ), MathF.Min( mins.z, position.z ) );
					maxs = new Vector3( MathF.Max( maxs.x, position.x ), MathF.Max( maxs.y, position.y ), MathF.Max( maxs.z, position.z ) );
				}

				indices.Add( packed );
			}
		}

		var capVertices = new List<Vertex>();
		var capIndices = new List<int>();
		AppendCaps( triangles, origin, worldSpace, capVertices, capIndices, ref mins, ref maxs );

		if ( vertices.Count < 3 || indices.Count < 3 )
			return null;

		var bounds = new BBox( mins, maxs );
		var mesh = new Mesh( Material.Load( MaterialPath ) );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = bounds;

		var builder = Model.Builder.AddMesh( mesh );
		var cut = Material.Load( CutMaterialPath );
		if ( cut.IsValid() && capVertices.Count >= 3 && capIndices.Count >= 3 )
		{
			var cap = new Mesh( cut );
			cap.CreateVertexBuffer( capVertices.Count, capVertices );
			cap.CreateIndexBuffer( capIndices.Count, capIndices );
			cap.Bounds = bounds;
			builder = builder.AddMesh( cap );
		}

		return builder.WithHullBounds( bounds ).WithViewBounds( bounds ).Create();
	}

	void AppendCaps( List<int> triangles, Vector3 origin, bool worldSpace, List<Vertex> vertices, List<int> indices, ref Vector3 mins, ref Vector3 maxs )
	{
		var full = new Dictionary<(long, long), int>();
		for ( var tri = 0; tri < taken.Length; tri++ )
		{
			for ( var edge = 0; edge < 3; edge++ )
			{
				var from = sourceIndices[tri * 3 + edge];
				var to = sourceIndices[tri * 3 + (edge + 1) % 3];
				var key = EdgeKey( Weld( sourceVerts[from].Position ), Weld( sourceVerts[to].Position ) );
				full.TryGetValue( key, out var count );
				full[key] = count + 1;
			}
		}

		var cut = new Dictionary<(long, long), (int from, int to)>();
		foreach ( var tri in triangles )
		{
			for ( var edge = 0; edge < 3; edge++ )
			{
				var from = sourceIndices[tri * 3 + edge];
				var to = sourceIndices[tri * 3 + (edge + 1) % 3];
				var key = EdgeKey( Weld( sourceVerts[from].Position ), Weld( sourceVerts[to].Position ) );
				if ( !cut.ContainsKey( key ) )
					cut[key] = (from, to);
				else
					cut.Remove( key );
			}
		}

		var next = new Dictionary<long, List<(long weld, int from, int to)>>();
		foreach ( var pair in cut )
		{
			if ( !full.TryGetValue( pair.Key, out var count ) || count < 2 )
				continue;

			var from = pair.Value.from;
			var to = pair.Value.to;
			var start = Weld( sourceVerts[from].Position );
			if ( !next.TryGetValue( start, out var list ) )
			{
				list = new List<(long, int, int)>();
				next[start] = list;
			}

			list.Add( (Weld( sourceVerts[to].Position ), from, to) );
		}

		var piece = Vector3.Zero;
		foreach ( var tri in triangles )
			piece += TriangleCenter( tri );

		if ( triangles.Count == 0 )
			return;

		piece /= triangles.Count;
		foreach ( var start in next.Keys.ToList() )
		{
			while ( next.TryGetValue( start, out var pending ) && pending.Count > 0 )
			{
				var loop = WalkLoop( start, next );
				if ( loop is not null )
					AppendLoop( loop, piece, origin, worldSpace, vertices, indices, ref mins, ref maxs );
			}
		}
	}

	List<int> WalkLoop( long start, Dictionary<long, List<(long weld, int from, int to)>> next )
	{
		var loop = new List<int>();
		var current = start;
		for ( var safety = 0; safety < 4096; safety++ )
		{
			if ( !next.TryGetValue( current, out var pending ) || pending.Count == 0 )
				return null;

			var step = pending[pending.Count - 1];
			pending.RemoveAt( pending.Count - 1 );
			if ( loop.Count == 0 || Weld( sourceVerts[loop[loop.Count - 1]].Position ) != current )
				loop.Add( step.from );

			current = step.weld;
			if ( current == start )
				return loop.Count >= 3 ? loop : null;
		}

		return null;
	}

	void AppendLoop( List<int> loop, Vector3 piece, Vector3 origin, bool worldSpace, List<Vertex> vertices, List<int> indices, ref Vector3 mins, ref Vector3 maxs )
	{
		var clean = new List<int>();
		foreach ( var index in loop )
		{
			if ( index < 0 || index >= sourceVerts.Length )
				continue;

			if ( clean.Count > 0 && Weld( sourceVerts[clean[clean.Count - 1]].Position ) == Weld( sourceVerts[index].Position ) )
				continue;

			clean.Add( index );
		}

		if ( clean.Count >= 2 && Weld( sourceVerts[clean[0]].Position ) == Weld( sourceVerts[clean[clean.Count - 1]].Position ) )
			clean.RemoveAt( clean.Count - 1 );

		if ( clean.Count < 3 )
			return;

		var center = Vector3.Zero;
		foreach ( var index in clean )
			center += sourceVerts[index].Position;

		center /= clean.Count;
		var outward = center - piece;
		outward = outward.Length > 0.001f ? outward.Normal : Vector3.Up;

		var tris = Triangulate( clean, outward );
		if ( tris.Count < 3 )
			return;

		var first = vertices.Count;
		foreach ( var index in clean )
		{
			var vertex = sourceVerts[index];
			if ( worldSpace )
			{
				vertex.Position = ToWorld( vertex.Position ) - origin;
				vertex.Normal = (visual.WorldRotation * outward).Normal;
			}
			else
			{
				vertex.Normal = outward;
			}

			vertices.Add( vertex );
			var placed = vertex.Position;
			mins = new Vector3( MathF.Min( mins.x, placed.x ), MathF.Min( mins.y, placed.y ), MathF.Min( mins.z, placed.z ) );
			maxs = new Vector3( MathF.Max( maxs.x, placed.x ), MathF.Max( maxs.y, placed.y ), MathF.Max( maxs.z, placed.z ) );
		}

		for ( var i = 0; i + 2 < tris.Count; i += 3 )
		{
			var a = first + tris[i];
			var b = first + tris[i + 1];
			var c = first + tris[i + 2];
			indices.Add( a );
			indices.Add( b );
			indices.Add( c );
			indices.Add( a );
			indices.Add( c );
			indices.Add( b );
		}
	}

	List<int> Triangulate( List<int> loop, Vector3 axis )
	{
		var tris = new List<int>();
		var count = loop.Count;
		if ( count < 3 )
			return tris;

		if ( axis.Length < 0.001f )
			axis = Vector3.Up;

		axis = axis.Normal;
		var helper = MathF.Abs( axis.z ) > 0.85f ? Vector3.Right : Vector3.Up;
		var tangent = Vector3.Cross( axis, helper );
		if ( tangent.Length < 0.001f )
			tangent = Vector3.Cross( axis, Vector3.Forward );

		tangent = tangent.Normal;
		var bitangent = Vector3.Cross( axis, tangent ).Normal;
		var origin = sourceVerts[loop[0]].Position;
		var flat = new Vector2[count];
		for ( var i = 0; i < count; i++ )
		{
			var delta = sourceVerts[loop[i]].Position - origin;
			flat[i] = new Vector2( Vector3.Dot( delta, tangent ), Vector3.Dot( delta, bitangent ) );
		}

		var area = 0f;
		for ( var i = 0; i < count; i++ )
		{
			var a = flat[i];
			var b = flat[(i + 1) % count];
			area += a.x * b.y - a.y * b.x;
		}

		var order = new List<int>( count );
		if ( area < 0f )
		{
			for ( var i = count - 1; i >= 0; i-- )
				order.Add( i );
		}
		else
		{
			for ( var i = 0; i < count; i++ )
				order.Add( i );
		}

		var guard = count * count;
		while ( order.Count > 3 && guard-- > 0 )
		{
			var clipped = false;
			for ( var i = 0; i < order.Count; i++ )
			{
				var prev = order[(i + order.Count - 1) % order.Count];
				var cur = order[i];
				var next = order[(i + 1) % order.Count];
				if ( !Ear( flat, order, prev, cur, next ) )
					continue;

				tris.Add( prev );
				tris.Add( cur );
				tris.Add( next );
				order.RemoveAt( i );
				clipped = true;
				break;
			}

			if ( !clipped )
				break;
		}

		if ( order.Count == 3 )
		{
			tris.Add( order[0] );
			tris.Add( order[1] );
			tris.Add( order[2] );
		}
		else
		{
			for ( var i = 1; i < order.Count - 1; i++ )
			{
				tris.Add( order[0] );
				tris.Add( order[i] );
				tris.Add( order[i + 1] );
			}
		}

		return tris;
	}

	static bool Ear( Vector2[] flat, List<int> order, int prev, int cur, int next )
	{
		var a = flat[prev];
		var b = flat[cur];
		var c = flat[next];
		if ( Cross2( b - a, c - a ) <= 0.0001f )
			return false;

		foreach ( var index in order )
		{
			if ( index == prev || index == cur || index == next )
				continue;

			if ( Inside( flat[index], a, b, c ) )
				return false;
		}

		return true;
	}

	static float Cross2( Vector2 a, Vector2 b ) => a.x * b.y - a.y * b.x;

	static bool Inside( Vector2 p, Vector2 a, Vector2 b, Vector2 c )
	{
		var ab = Cross2( b - a, p - a );
		var bc = Cross2( c - b, p - b );
		var ca = Cross2( a - c, p - c );
		return ab > 0.0001f && bc > 0.0001f && ca > 0.0001f;
	}

	static (long, long) EdgeKey( long a, long b ) => a < b ? (a, b) : (b, a);

	int Remaining()
	{
		var count = 0;
		for ( var tri = 0; tri < taken.Length; tri++ )
		{
			if ( !taken[tri] )
				count++;
		}

		return count;
	}

	Vector3 TriangleCenter( int tri )
	{
		var center = Vector3.Zero;
		for ( var corner = 0; corner < 3; corner++ )
			center += sourceVerts[sourceIndices[tri * 3 + corner]].Position;

		return center / 3f;
	}

	Vector3 ToWorld( Vector3 model )
	{
		var scale = visual.WorldScale;
		var scaled = new Vector3( model.x * scale.x, model.y * scale.y, model.z * scale.z );
		return visual.WorldPosition + visual.WorldRotation * scaled;
	}

	void PaintFlash()
	{
		var renderer = visual.IsValid() ? visual.GetComponent<ModelRenderer>() : null;
		if ( !renderer.IsValid() )
			return;

		var white = Time.Now < flashUntil ? 1f : 0f;
		renderer.Attributes.Set( "HitFlash", white );
	}

	protected override void OnDestroy()
	{
		if ( loop.IsValid() )
			loop.Shields.Remove( this );
	}
}

sealed class ShieldShard : Component
{
	Vector3 velocity;
	Vector3 spin;
	ModelRenderer mesh;
	Color tint;
	float life;
	float ground;

	public static void Toss( Scene scene, Vector3 at, Vector2 normal, Model piece )
	{
		if ( !scene.IsValid() || !piece.IsValid() )
			return;

		var go = scene.CreateObject();
		go.Name = "Shield Shard";
		go.WorldPosition = at;
		go.WorldRotation = Rotation.Identity;
		go.AddComponent<ShieldShard>().Arm( normal, piece, at.z );
	}

	void Arm( Vector2 normal, Model piece, float floor )
	{
		tint = Color.White;
		ground = MathF.Min( floor, 8f );
		life = Game.Random.Float( 0.7f, 1.1f );

		mesh = GameObject.AddComponent<ModelRenderer>();
		mesh.Model = piece;
		mesh.Tint = tint;
		Blocks.NoEnemyShadow( mesh );

		var kick = (new Vector3( normal.x, normal.y, 0f ) * 0.4f + Vector3.Up).Normal;
		velocity = kick * Game.Random.Float( 140f, 230f ) + Vector3.Up * Game.Random.Float( 80f, 160f );
		spin = new Vector3( Game.Random.Float( -10f, 10f ), Game.Random.Float( -10f, 10f ), Game.Random.Float( -14f, 14f ) );
	}

	protected override void OnUpdate()
	{
		var dt = Time.Delta;
		life -= dt;
		if ( life <= 0f )
		{
			GameObject.Destroy();
			return;
		}

		velocity += Vector3.Down * 900f * dt;
		var next = WorldPosition + velocity * dt;
		if ( next.z < ground )
		{
			next.z = ground;
			if ( velocity.z < 0f )
				velocity = new Vector3( velocity.x * 0.55f, velocity.y * 0.55f, velocity.z * -0.28f );
		}

		WorldPosition = next;
		WorldRotation *= Rotation.FromAxis( spin.Length > 0.01f ? spin.Normal : Vector3.Up, MathX.RadianToDegree( spin.Length * dt ) );

		var fade = life < 0.25f ? Math.Clamp( life / 0.25f, 0f, 1f ) : 1f;
		if ( mesh.IsValid() )
			mesh.Tint = tint.WithAlpha( fade );
	}
}
