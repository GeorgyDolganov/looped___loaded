namespace LoopedLoaded;

sealed class ShieldBreak
{
	const string CutMaterialPath = "materials/boss_shield/boss_shield_cut.vmat";

	readonly GameObject visual;
	readonly string shellMaterial;

	public ShieldBreak( GameObject visual, string shellMaterial )
	{
		this.visual = visual;
		this.shellMaterial = shellMaterial;
	}

	Vertex[] sourceVerts;
	int[] sourceIndices;
	bool[] taken;
	int[][] neighbors;

	public void Flake( Scene scene, Vector2 normal, int count, BoxCollider hull = null )
	{
		if ( !EnsureSource() )
			return;

		var away = normal.Length > 0.01f ? normal.Normal : Vector2.Right;
		var patch = TakeBite();
		if ( patch.Count > 0 )
			TossPatch( patch, away, scene );

		if ( count > 1 )
		{
			var pieces = 0;
			while ( Remaining() > 0 && pieces < 8 )
			{
				var more = TakeBite();
				if ( more.Count == 0 )
					break;

				TossPatch( more, away, scene );
				pieces++;
			}
		}

		if ( Remaining() > 0 )
			RebuildShield( hull );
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

	void TossPatch( List<int> triangles, Vector2 away, Scene scene )
	{
		foreach ( var cluster in Split( triangles ) )
		{
			var origin = Vector3.Zero;
			var corners = 0;
			foreach ( var tri in cluster )
			{
				for ( var corner = 0; corner < 3; corner++ )
				{
					origin += ToWorld( sourceVerts[sourceIndices[tri * 3 + corner]].Position );
					corners++;
				}
			}

			if ( corners == 0 )
				continue;

			origin /= corners;
			var piece = BuildMesh( cluster, origin, true );
			if ( !piece.IsValid() )
				continue;

			ShieldShard.Toss( scene, origin, away, piece );
		}
	}

	List<List<int>> Split( List<int> triangles )
	{
		var clusters = new List<List<int>>();
		if ( triangles.Count == 0 )
			return clusters;

		var pool = new HashSet<int>( triangles );
		var pieces = Math.Clamp( triangles.Count / 10, 6, 18 );
		var budget = Math.Max( 4, triangles.Count / pieces );
		while ( pool.Count > 0 )
		{
			var skip = Game.Random.Int( 0, pool.Count - 1 );
			var seed = -1;
			foreach ( var tri in pool )
			{
				if ( skip-- > 0 )
					continue;

				seed = tri;
				break;
			}

			if ( seed < 0 )
				break;

			var size = Math.Min( pool.Count, budget + Game.Random.Int( 0, Math.Max( 1, budget / 2 ) ) );
			var cluster = new List<int>();
			var queue = new Queue<int>();
			queue.Enqueue( seed );
			while ( queue.Count > 0 && cluster.Count < size )
			{
				var tri = queue.Dequeue();
				if ( !pool.Remove( tri ) )
					continue;

				cluster.Add( tri );
				foreach ( var next in neighbors[tri] )
				{
					if ( pool.Contains( next ) )
						queue.Enqueue( next );
				}
			}

			if ( cluster.Count > 0 )
				clusters.Add( cluster );
		}

		return clusters;
	}

	void RebuildShield( BoxCollider hull )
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
		var mesh = new Mesh( Material.Load( shellMaterial ) );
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
		var placed = new Vector3( model.x * scale.x, model.y * scale.y, model.z * scale.z );
		return visual.WorldPosition + visual.WorldRotation * placed;
	}
}
