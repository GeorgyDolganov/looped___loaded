namespace LoopedLoaded;

// A spike left on the arena floor. It uses models/spike.vmdl. It is not an enemy and does not
// block the player. Every new step takes one pellet's damage. A mine blasts once. The spike stays
// until its own timer, or until the lap ends when it has none. Stepping does not return the round.
public sealed class FloorSpike : Component
{
	public const float Side = 32f;
	public const float Spacing = 48f;
	public const float BuckSpacing = Spacing * 2f;
	const string ModelPath = "models/spike.vmdl";

	static readonly Color BareTint = Color.White;
	static readonly Color MineTint = new Color( 0.78f, 0.62f, 0.42f );
	static readonly Color ElectricTint = new Color( 0.45f, 0.70f, 0.82f );
	static readonly Color BothTint = new Color( 0.70f, 0.55f, 0.82f );
	static int nextLink;

	public Vector2 Flat { get; private set; }
	public float Life { get; private set; } = -1f;
	public bool Mine { get; private set; }
	public bool Electric { get; private set; }
	public bool Ghost { get; private set; }
	public int Share { get; private set; }
	public int TickDamage { get; private set; }
	public int BeamRank { get; private set; } = 1;
	public float BeamWidth { get; private set; } = 8f;
	public int LinkId { get; private set; }
	public Color Tint { get; private set; } = BareTint;

	readonly HashSet<Enemy> standing = new();
	GameLoop loop;
	GunRecipe recipe;
	bool armed;
	bool removed;
	bool holdDone;
	bool blasted;
	SpikeHold hold;

	public static Color TintFor( bool mine, bool electric )
	{
		if ( mine && electric )
			return BothTint;
		if ( mine )
			return MineTint;
		if ( electric )
			return ElectricTint;
		return BareTint;
	}

	public static bool OnFloor( GameLoop loop, Vector2 flat )
	{
		if ( !loop.IsValid() || !loop.Arena.IsValid() )
			return false;

		var geo = loop.Geometry;
		if ( geo is null )
			return false;

		var outer = geo.TrackRadius - GameSettings.Enemies.TrackPad;
		if ( flat.Length > outer )
			return false;

		// The core solid is 36 thick and centered on its wall plane, so the open floor starts 18 outside that plane.
		const float coreSkin = 18f;
		return geo.CoreGap( flat ) >= coreSkin;
	}

	public static FloorSpike Spawn( GameLoop loop, Vector2 flat, GunRecipe recipe, int share, float life, bool mine, int ticks, Color tint, SpikeHold hold = null )
	{
		if ( !loop.IsValid() || !loop.Scene.IsValid() )
		{
			hold?.ReleaseOne( flat );
			return null;
		}

		var go = loop.Scene.CreateObject();
		go.Name = "Floor Spike";
		var spike = go.AddComponent<FloorSpike>();
		spike.Arm( loop, flat, recipe, share, life, mine, ticks, tint, hold );
		return spike;
	}

	void Arm( GameLoop host, Vector2 flat, GunRecipe gun, int share, float life, bool mine, int ticks, Color tint, SpikeHold shot )
	{
		loop = host;
		hold = shot;
		Flat = flat;
		recipe = gun;
		Share = share;
		Life = life;
		Mine = mine;
		Tint = tint;
		Electric = ticks > 0;
		Ghost = gun.Ghost;
		TickDamage = Math.Max( 1, gun.Damage );
		BeamWidth = MathF.Max( 8f, gun.BeamWidth );
		BeamRank = Math.Clamp( gun.BeamRank, 1, 3 );
		LinkId = ++nextLink;

		GameObject.WorldPosition = Vector3.Zero;
		AttachModel( host, flat, tint );
		host.Spikes.Add( this );
		armed = true;
		TouchEnemies();
	}

	void AttachModel( GameLoop host, Vector2 flat, Color tint )
	{
		var model = Model.Load( ModelPath );
		var mesh = Scene.CreateObject();
		mesh.Name = "Spike";
		mesh.Parent = GameObject;
		mesh.LocalRotation = Rotation.Identity;

		var bounds = model.IsValid() ? model.Bounds : default;
		var foot = MathF.Max( bounds.Size.x, bounds.Size.y );
		var scale = (foot > 0.001f ? Side / foot : 1f) * (4f / 3f);
		mesh.LocalScale = Vector3.One * scale;
		mesh.WorldPosition = host.Geometry.ToPlayWorld( flat ) + Vector3.Up * (-bounds.Mins.z * scale);

		var renderer = mesh.AddComponent<ModelRenderer>();
		renderer.Model = model;
		renderer.Tint = tint;
		renderer.RenderType = ModelRenderer.ShadowRenderType.On;
	}

	// Timer expiry or a lap wipe. No damage and no mine.
	public void Remove()
	{
		if ( removed )
			return;

		removed = true;
		ReleaseHold();
		if ( loop.IsValid() )
			loop.Spikes.Remove( this );

		if ( GameObject.IsValid() )
			GameObject.Destroy();
	}

	protected override void OnDestroy()
	{
		removed = true;
		ReleaseHold();
		if ( loop.IsValid() )
			loop.Spikes.Remove( this );
	}

	void ReleaseHold()
	{
		if ( holdDone )
			return;

		holdDone = true;
		hold?.ReleaseOne( Flat );
	}

	protected override void OnUpdate()
	{
		if ( !armed || removed || !loop.IsValid() || loop.IsFrozen )
			return;

		if ( Life >= 0f )
		{
			Life -= Time.Delta;
			if ( Life <= 0f )
			{
				Remove();
				return;
			}
		}

		TouchEnemies();
	}

	void TouchEnemies()
	{
		if ( removed || !loop.IsValid() )
			return;

		var reach = Side * 0.5f;
		var now = new HashSet<Enemy>();
		loop.BeginEnemyScan();
		try
		{
			foreach ( var enemy in loop.Enemies )
			{
				if ( !enemy.IsValid() || !enemy.Alive )
					continue;

				if ( (enemy.Flat - Flat).Length > enemy.Radius + reach )
					continue;

				now.Add( enemy );
			}
		}
		finally
		{
			if ( loop.IsValid() )
				loop.EndEnemyScan();
		}

		foreach ( var enemy in now )
		{
			if ( !standing.Contains( enemy ) )
				StrikeEntry( enemy );
		}

		standing.Clear();
		foreach ( var enemy in now )
			standing.Add( enemy );
	}

	void StrikeEntry( Enemy enemy )
	{
		if ( removed || !enemy.IsValid() || !enemy.Alive || !loop.IsValid() )
			return;

		var incoming = enemy.Flat - Flat;
		incoming = incoming.Length > 0.01f ? incoming.Normal : Vector2.Right;
		var world = loop.Geometry.ToPlayWorld( Flat );
		if ( enemy.BlocksFrom( incoming, null ) )
		{
			enemy.SoakPlate( Share, world, -incoming );
		}
		else
		{
			if ( Share > 0 )
				enemy.Damage( Share, null );

			if ( recipe.KickForce > 1f && loop.Runner.IsValid() )
			{
				var away = enemy.Flat - loop.Runner.Flat;
				var gap = away.Length;
				if ( gap > 0.01f && gap <= recipe.KickRange )
					enemy.Shove( away.Normal * recipe.KickForce );
			}

			if ( recipe.StunTime > 0.01f )
				enemy.Stun( recipe.StunTime );
		}

		if ( Mine )
			Detonate();
	}

	void Detonate()
	{
		if ( removed || blasted || !Mine || !loop.IsValid() )
			return;

		blasted = true;
		var damage = Math.Max( 1, recipe.SplashDamage );
		var blasts = 1 + Math.Max( 0, recipe.ExtraSplash );
		for ( var i = 0; i < blasts; i++ )
			RoundCombat.Blast( loop, Flat, recipe.Splash, damage, null, Tint, recipe.FriendlySplash, breakBlocks: false );
	}
}
