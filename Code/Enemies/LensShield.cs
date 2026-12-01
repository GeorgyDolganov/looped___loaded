namespace LoopedLoaded;

public sealed class LensShield : Component
{
	const string ModelPath = "models/boss_shield.vmdl";
	const string MaterialPath = "materials/boss_shield/boss_shield.vmat";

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
			ArenaSounds.Hit( at );

			var renderer = visual.IsValid() ? visual.GetComponent<ModelRenderer>() : null;
			if ( renderer.IsValid() )
				renderer.Tint = CrackedTint;
			return;
		}

		ImpactFlash.Spawn( Scene, at, ShieldTint, 1.2f );
		WallSparks.Spawn( Scene, at, normal, new Color( 1f, 0.86f, 0.55f ) );
		ArenaSounds.Crack( at );

		if ( loop.IsValid() )
			loop.Shields.Remove( this );

		GameObject.Destroy();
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
