namespace LoopedLoaded;

public sealed class RunLoadout
{
	public int BonusDamage;
	readonly Dictionary<TrinketDef, int> levels = new();
	internal readonly List<TrinketStep> Steps = new();

	public int TraitLevel( TrinketDef card )
	{
		var key = Key( card );
		if ( key is null )
			return 0;

		return levels.TryGetValue( key, out var level ) ? level : 0;
	}

	TrinketDef Key( TrinketDef card )
	{
		if ( card is null )
			return null;

		if ( levels.ContainsKey( card ) )
			return card;

		foreach ( var pair in levels )
		{
			if ( pair.Key is not null && pair.Key.Id == card.Id )
				return pair.Key;
		}

		return card;
	}

	public bool Has( TrinketDef card ) => TraitLevel( card ) > 0;

	public IEnumerable<KeyValuePair<TrinketDef, int>> Owned()
	{
		foreach ( var pair in levels )
		{
			if ( pair.Value > 0 && pair.Key is not null )
				yield return pair;
		}
	}

	public void Clear()
	{
		levels.Clear();
		BonusDamage = 0;
	}

	public void Install( TrinketDef card )
	{
		if ( card is null )
			return;

		levels[Key( card )] = Math.Min( card.Cap, TraitLevel( card ) + 1 );
	}

	public void Remove( TrinketDef card )
	{
		if ( card is null )
			return;

		var key = Key( card );
		var level = TraitLevel( card ) - 1;
		if ( level > 0 )
			levels[key] = level;
		else
			levels.Remove( key );
	}

	public RunLoadout Clone()
	{
		var copy = new RunLoadout { BonusDamage = BonusDamage };
		foreach ( var pair in levels )
			copy.levels[pair.Key] = pair.Value;
		return copy;
	}

	public GunRecipe Peek( TrinketDef card )
	{
		if ( card is null )
			return Recipe();

		var key = Key( card );
		var old = TraitLevel( card );
		levels[key] = Math.Min( card.Cap, old + 1 );
		var recipe = Recipe();
		if ( old <= 0 )
			levels.Remove( key );
		else
			levels[key] = old;
		return recipe;
	}

	public GunRecipe Recipe() => TrinketBuild.Compile( this );
}

public struct GunRecipe
{
	public bool Beam;
	public bool Auto;
	public int Count;
	public float Cone;
	public int Damage;
	public int Pierce;
	public int Bounces;
	public int BounceDamage;
	public float BounceSpeed;
	public float Energy;
	public float SpeedScale;
	public float Radius;
	public float Splash;
	public int SplashDamage;
	public int ExtraSplash;
	public bool FriendlySplash;
	public bool PerPelletSplash;
	public bool RampPierce;
	public bool Nail;
	public float StickTime;
	public float RangeCut;
	public float RangePad;
	public float RangeMul;
	public float Falloff;
	public float KickForce;
	public float KickRange;
	public float StunTime;
	public float StunRange;
	public float Cycle;
	public int Burst;
	public float WalkStep;
	public bool Bite;
	public float Reload;
	public float BoreWait;
	public float BeamPad;
	public float BeamPerSecond;
	public float BeamMaxHold;
	public int BeamHit;
	public float BeamTick;
	public int BeamTicks;
	public float BeamRange;
	public float BeamWidth;
	public int BeamRank;
	public bool BeamSear;
	public float BeamArc;
	public bool BeamShunt;
	public bool BeamLinger;
	public float Dodge;
	public float Pickup;
	public bool Fetch;
	public bool FetchHarm;
	public bool Ghost;
	public bool Spike;
}

public struct RoundFlight
{
	public Color Tint;
	public int Damage;
	public int PierceCharges;
	public int MaxBounces;
	public int BounceDamage;
	public float BounceSpeed;
	public float Energy;
	public float SpeedScale;
	public float ExplosiveRadius;
	public int SplashDamage;
	public int ExtraSplashes;
	public bool FriendlySplash;
	public bool RampPierce;
	public bool Bite;
	public int BurstId;
	public int VolleyIndex;
	public float Falloff;
	public float KickForce;
	public float KickRange;
	public float StunTime;
	public float StunRange;
	public float StickTime;
	public bool Nail;
	public bool Fetch;
	public bool FetchHarm;
	public bool Ghost;
	public float FreezeDuration;
	public float FreezeScale;
	public ShotVolley Volley;
}

public sealed class ShotVolley
{
	public int Alive;
	public bool Splashed;
	public bool PerPellet;
	public bool Closed;
	public Vector2 LastFlat;
	readonly HashSet<Enemy> crowd = new();

	public bool CanFirstSplash() => PerPellet || !Splashed;

	public bool TrySplash()
	{
		if ( !CanFirstSplash() )
			return false;

		Splashed = true;
		return true;
	}

	public bool TryCrowd( Enemy enemy )
	{
		if ( enemy is null || !enemy.IsValid() )
			return false;

		return crowd.Add( enemy );
	}
}

public static class ShotRange
{
	public static void Apply( ref GunRecipe recipe, GameLoop loop )
	{
		if ( recipe.Falloff > 1f || recipe.Falloff < 0f )
			return;

		var mul = recipe.RangeMul > 0.0001f ? recipe.RangeMul : 1f;
		if ( recipe.RangeCut <= 0.0001f )
		{
			if ( mul > 1.0001f )
			{
				recipe.Energy *= mul;
				recipe.Falloff = -1f;
			}

			return;
		}

		var range = GameSettings.Traits.EnergyBase - recipe.RangeCut * Span( loop );
		range = MathF.Max( range, Floor( loop ) );
		range += MathF.Max( 0f, recipe.RangePad );
		range *= mul;
		recipe.Falloff = range;
		recipe.Energy = MathF.Min( recipe.Energy * mul, range );
	}

	public static float Span( GameLoop loop )
	{
		var radius = loop.IsValid() && loop.Geometry is not null ? loop.Geometry.BoundaryRadius : 1170f;
		return radius * 4f;
	}

	public static float Floor( GameLoop loop )
	{
		if ( !loop.IsValid() || !loop.Runner.IsValid() )
			return 770f;

		var from = loop.Runner.Flat;
		var nearest = float.MaxValue;
		var found = false;
		foreach ( var enemy in loop.Enemies )
		{
			if ( !enemy.IsValid() || !enemy.Alive || !Locations.IsBoss( enemy.Kind ) )
				continue;

			found = true;
			var gap = (enemy.Flat - from).Length - enemy.Radius;
			if ( gap < nearest )
				nearest = gap;
		}

		if ( found )
			return MathF.Max( 0f, nearest );

		var core = loop.Geometry is not null ? loop.Geometry.CoreRadius : 230f;
		return MathF.Max( 0f, from.Length - core );
	}
}

public enum RunPhase
{
	Menu,
	Playing,
	DecideLap,
	DecideRing,
	PickTrait,
	Dead,
	Extracted,
	Won,
	City
}
