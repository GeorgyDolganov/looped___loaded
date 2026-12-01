namespace LoopedLoaded;

public static class WallSparks
{
	const int BurstCap = 4;

	static float seen = float.NaN;
	static int bursts;

	public static void Spawn( Scene scene, Vector3 position, Vector2 normal, Color tint )
	{
		if ( !scene.IsValid() || GraphicsProfile.MaxParticles <= 0 || !Allow() )
			return;

		var texture = Texture.Load( "textures/projectile_particle.png" );
		if ( !texture.IsValid() )
			return;

		var outDir = normal.Length > 0.01f ? normal.Normal : Vector2.Zero;
		var go = scene.CreateObject();
		go.Name = "Wall Sparks";
		go.WorldPosition = position + new Vector3( outDir.x, outDir.y, 0f ) * 8f + Vector3.Up * 6f;

		var count = GraphicsProfile.MaxParticles >= 32 ? 9 : 5;
		var effect = go.AddComponent<ParticleEffect>();
		effect.MaxParticles = count;
		effect.Lifetime = 0.32f;
		effect.LocalSpace = 0f;
		effect.ApplyAlpha = true;
		effect.Alpha = 1f;
		effect.ApplyShape = true;
		effect.Scale = 11f;
		effect.ApplyRotation = true;
		effect.InitialRoll = Roll();
		effect.Damping = 3.4f;
		effect.Brightness = 1.8f;
		effect.Tint = Color.Lerp( Color.White, tint, 0.4f );
		effect.InitialVelocity = new Vector3( outDir.x, outDir.y, 0.35f ) * 240f;
		effect.StartVelocity = 110f;

		var life = go.AddComponent<ShotSparkLife>();
		life.StartSize = 11f;
		life.EndSize = 2.2f;

		var renderer = go.AddComponent<ParticleSpriteRenderer>();
		renderer.Sprite = Sprite.FromTexture( texture );
		renderer.Additive = true;
		renderer.Lighting = false;
		renderer.Shadows = false;
		renderer.Opaque = false;
		renderer.FaceVelocity = true;
		renderer.RotationOffset = 75f;
		renderer.Alignment = ParticleSpriteRenderer.BillboardAlignment.LookAtCamera;
		renderer.TextureFilter = Sandbox.Rendering.FilterMode.Point;

		var emitter = go.AddComponent<ParticleSphereEmitter>();
		emitter.Loop = false;
		emitter.DestroyOnEnd = false;
		emitter.Duration = 0.02f;
		emitter.Radius = 4f;
		emitter.Burst = count;
		emitter.Rate = 0f;

		var fade = go.AddComponent<ShotSparkFade>();
		fade.Arm( 0.4f );
	}

	static bool Allow()
	{
		if ( seen != Time.Now )
		{
			seen = Time.Now;
			bursts = 0;
		}

		if ( bursts >= BurstCap )
			return false;

		bursts++;
		return true;
	}

	static ParticleFloat Roll() => new()
	{
		Type = ParticleFloat.ValueType.Range,
		Evaluation = ParticleFloat.EvaluationType.Seed,
		ConstantA = -22f,
		ConstantB = 22f
	};
}
