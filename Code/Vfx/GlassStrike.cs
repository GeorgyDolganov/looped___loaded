namespace LoopedLoaded;

public sealed class GlassStrike : Component
{
	public const float Duration = 0.24f;

	static readonly Color Spark = new Color( 0.72f, 0.92f, 1f );

	ModelRenderer mesh;
	PointLight glow;
	float born;

	public static void Spawn( Scene scene, ModelRenderer mesh, Vector3 at )
	{
		if ( !scene.IsValid() )
			return;

		var go = scene.CreateObject();
		go.Name = "Glass Hit";
		go.WorldPosition = at;

		var strike = go.AddComponent<GlassStrike>();
		strike.mesh = mesh;
	}

	protected override void OnStart()
	{
		born = Time.Now;
		if ( mesh.IsValid() )
			mesh.Attributes.Set( "HitFlash", 1f );

		glow = GraphicsApply.AddShotLight( GameObject, Spark * 11f, 170f );
	}

	protected override void OnUpdate()
	{
		var t = (Time.Now - born) / Duration;
		if ( t >= 1f )
		{
			if ( mesh.IsValid() )
				mesh.Attributes.Set( "HitFlash", 0f );

			GameObject.Destroy();
			return;
		}

		var fade = 1f - t;
		fade *= fade;

		if ( mesh.IsValid() )
			mesh.Attributes.Set( "HitFlash", fade );

		if ( glow.IsValid() )
			glow.LightColor = Spark * (11f * fade);
	}
}
