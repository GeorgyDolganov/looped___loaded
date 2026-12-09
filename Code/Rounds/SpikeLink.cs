namespace LoopedLoaded;

// Straight electrify segments between every pair of spikes that were launched with a beam.
// Crossing one deals a single full tick. The segment stops at a wall unless the shot had ghost.
public sealed class SpikeLink : Component
{
	readonly List<PolyLine> lines = new();
	readonly Dictionary<long, HashSet<Enemy>> inside = new();
	readonly List<long> dropKeys = new();

	public static void Present( GameLoop loop )
	{
		if ( !loop.IsValid() || !loop.Scene.IsValid() )
			return;

		SpikeLink link = null;
		foreach ( var found in loop.Scene.GetAllComponents<SpikeLink>() )
		{
			if ( !found.IsValid() )
				continue;

			link = found;
			break;
		}

		if ( !link.IsValid() )
		{
			var go = loop.Scene.CreateObject();
			go.Name = "Spike Links";
			link = go.AddComponent<SpikeLink>();
		}

		link.Refresh( loop );
	}

	void Refresh( GameLoop loop )
	{
		var geometry = loop.Geometry;
		var spikes = new List<FloorSpike>();
		foreach ( var spike in loop.Spikes )
		{
			if ( spike.IsValid() && spike.Electric )
				spikes.Add( spike );
		}

		var drawn = 0;
		var live = new HashSet<long>();
		for ( var i = 0; i < spikes.Count; i++ )
		{
			for ( var j = i + 1; j < spikes.Count; j++ )
			{
				var a = spikes[i];
				var b = spikes[j];
				var key = Key( a.LinkId, b.LinkId );
				live.Add( key );
				var ghost = a.Ghost || b.Ghost;
				var end = Clip( geometry, a.Flat, b.Flat, ghost );
				var rank = Math.Clamp( Math.Max( a.BeamRank, b.BeamRank ), 1, 3 );
				var width = MathF.Max( a.BeamWidth, b.BeamWidth );
				var seed = a.LinkId * 9176 + b.LinkId * 13 + (int)(RealTime.Now * 14f);
				Draw( loop, drawn, LightningPath.Bolt( a.Flat, end, rank, seed ), rank, width );
				drawn++;

				if ( !loop.IsFrozen )
					Cross( loop, a.Flat, end, width, Math.Max( a.TickDamage, b.TickDamage ), key );
			}
		}

		for ( var i = drawn; i < lines.Count; i++ )
		{
			if ( lines[i].IsValid() )
				lines[i].Clear();
		}

		dropKeys.Clear();
		foreach ( var key in inside.Keys )
		{
			if ( !live.Contains( key ) )
				dropKeys.Add( key );
		}

		foreach ( var key in dropKeys )
			inside.Remove( key );
	}

	void Cross( GameLoop loop, Vector2 from, Vector2 to, float width, int damage, long key )
	{
		if ( !inside.TryGetValue( key, out var held ) )
		{
			held = new HashSet<Enemy>();
			inside[key] = held;
		}

		var now = new List<Enemy>();
		loop.BeginEnemyScan();
		try
		{
			foreach ( var enemy in loop.Enemies )
			{
				if ( !enemy.IsValid() || !enemy.Alive )
					continue;

				if ( RoundCombat.PointSegment( enemy.Flat, from, to ) > width + enemy.Radius )
					continue;

				now.Add( enemy );
			}
		}
		finally
		{
			if ( loop.IsValid() )
				loop.EndEnemyScan();
		}

		var incoming = to - from;
		incoming = incoming.Length > 0.01f ? incoming.Normal : Vector2.Right;
		foreach ( var enemy in now )
		{
			if ( held.Contains( enemy ) || !enemy.IsValid() || !enemy.Alive )
				continue;

			var at = loop.Geometry is not null ? loop.Geometry.ToPlayWorld( enemy.Flat ) : enemy.WorldPosition;
			if ( enemy.BlocksFrom( incoming, null ) )
			{
				enemy.SoakPlate( damage, at, -incoming );
				continue;
			}

			enemy.Damage( damage, 0f, 1f );
		}

		held.Clear();
		foreach ( var enemy in now )
			held.Add( enemy );
	}

	void Draw( GameLoop loop, int index, List<Vector2> bolt, int rank, float beamWidth )
	{
		if ( loop.Geometry is null || bolt is null || bolt.Count < 2 )
			return;

		while ( lines.Count <= index )
		{
			var go = Scene.CreateObject();
			go.Name = "Spike Bolt";
			go.Parent = GameObject;
			lines.Add( go.AddComponent<PolyLine>() );
		}

		var wave = MathF.Abs( MathF.Sin( RealTime.Now * (14f + rank * 5f) ) );
		var pulse = 0.2f + 0.8f * wave;
		var hue = new Color( 0.15f, 0.90f, 0.85f );
		var girth = MathF.Max( 1f, beamWidth / 8f );
		var width = (rank >= 3 ? 9f : rank >= 2 ? 7f : 5f) * (0.45f + wave) * girth;
		var world = new List<Vector3>( bolt.Count );
		foreach ( var point in bolt )
			world.Add( loop.Geometry.ToPlayWorld( point ) );

		var boltLine = lines[index];
		boltLine.HeadTint = hue * pulse;
		boltLine.TailTint = hue * (0.15f + pulse * 0.85f);
		boltLine.HeadWidth = width;
		boltLine.TailWidth = (rank >= 2 ? 3f : 2.2f) * (0.45f + wave) * girth;
		boltLine.Apply();
		boltLine.SetPoints( world );
	}

	static Vector2 Clip( ArenaGeometry geometry, Vector2 from, Vector2 to, bool ghost )
	{
		var span = to - from;
		var remain = span.Length;
		if ( geometry is null || remain < 1f )
			return to;

		var dir = span / remain;
		var cursor = from;
		var slips = 0;
		while ( remain > 1f && slips < 8 )
		{
			if ( !geometry.TraceRay( cursor, dir, remain, out var hit ) )
				return to;

			if ( ghost && ArenaGeometry.Obstacle( hit.Kind ) )
			{
				var skip = MathF.Min( remain, MathF.Max( 2f, hit.Distance + 2f ) );
				cursor += dir * skip;
				remain -= skip;
				slips++;
				continue;
			}

			var stop = MathF.Max( 0f, hit.Distance - 1f );
			return cursor + dir * MathF.Min( remain, stop );
		}

		return cursor;
	}

	static long Key( int a, int b )
	{
		var lo = Math.Min( a, b );
		var hi = Math.Max( a, b );
		return ((long)lo << 32) | (uint)hi;
	}
}
