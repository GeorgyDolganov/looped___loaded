// glass_wall: a standalone module, the whole shader for Borealis.Vulkan (docs/reference/borealis-standalone-modules.md).

// HEADER: Description = "";

#include "sbox/pass.slangh"

Mode( Forward );
Mode( Depth );
Mode( ToolsShadingComplexity, "tools_shading_complexity.shader" );
#include "sbox/features.slangh"

#ifndef S_ALPHA_TEST
#define S_ALPHA_TEST 0
#endif
#ifndef S_TRANSLUCENT
#define S_TRANSLUCENT 0
#endif

#include "sbox/shared.slangh"
#include "sbox/procedural.slangh"

#define S_UV2 1

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
	float4 vColor : COLOR0 < Semantic( Color ); >;
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
	float3 vPositionOs : TEXCOORD14;
	float3 vNormalOs : TEXCOORD15;
	float4 vTangentUOs_flTangentVSign : TANGENT	< Semantic( TangentU_SignV ); >;
	float4 vColor : COLOR0;
	float4 vTintColor : COLOR1;
	#if ( PROGRAM == VFX_PROGRAM_PS )
		bool vFrontFacing : SV_IsFrontFace;
	#endif
};

#if ( PROGRAM == VFX_PROGRAM_VS )
#include "sbox/vertex.slangh"

[shader( "vertex" )] PixelInput MainVs( VertexInput v )
{
	
	PixelInput i = ProcessVertex( v );
	i.vPositionOs = v.vPositionOs.xyz;
	i.vColor = v.vColor;
	
	ExtraShaderData_t extraShaderData = GetExtraPerInstanceShaderData( v.nInstanceTransformID );
	i.vTintColor = extraShaderData.vTint;
	
	VS_DecodeObjectSpaceNormalAndTangent( v, i.vNormalOs, i.vTangentUOs_flTangentVSign );
	return FinalizeVertex( i );
	
}

#endif // VS

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "sbox/pixel.slangh"
RenderState( CullMode, F_RENDER_BACKFACES ? NONE : DEFAULT );
BoolAttribute( DoNotCastShadows, F_DO_NOT_CAST_SHADOWS ? true : false );
	
SamplerState g_sSampler0 < Filter( POINT ); AddressU( WRAP ); AddressV( WRAP ); >;
CreateInputTexture2D( Texture_ps_0, Srgb, 8, "None", "_color", ",0/,0/0", DefaultFile( "materials/dev/white_color.tga" ) );
Texture2D g_tTexture_ps_0 < Channel( RGBA, Box( Texture_ps_0 ), Srgb ); OutputFormat( DXT5 ); SrgbRead( True ); >;
TextureAttribute( LightSim_DiffuseAlbedoTexture, g_tTexture_ps_0 )
TextureAttribute( RepresentativeTexture, g_tTexture_ps_0 )

float g_flHitFlash < Attribute( "HitFlash" ); Default( 0 ); >;

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	
	Material m = Material::Init( i );
	m.Albedo = float3( 1, 1, 1 );
	m.Normal = float3( 0, 0, 1 );
	m.Roughness = 1;
	m.Metalness = 0;
	m.AmbientOcclusion = 1;
	m.TintMask = 1;
	m.Opacity = 1;
	m.Emission = float3( 0, 0, 0 );
	m.Transmission = 0;
	
	float4 l_0 = Tex2DS( g_tTexture_ps_0, g_sSampler0, i.vTextureCoords.xy );
	float3 rgb = l_0.xyz;
	float luma = dot( rgb, float3( 0.22, 0.48, 0.30 ) );
	float scar = saturate( (luma - 0.84) * 10.0 ) * saturate( (rgb.b - rgb.r) * 8.0 );
	float flash = saturate( g_flHitFlash );
	float3 ice = float3( 0.62, 0.90, 1.0 );

	m.Albedo = lerp( rgb, ice, max( scar * 0.35, flash * 0.5 ) );
	m.Emission = ice * (scar * 2.2 + flash * 1.45);
	m.Opacity = 1;
	m.Roughness = 1;
	m.Metalness = 0;
	m.AmbientOcclusion = 1;
	
	
	m.AmbientOcclusion = saturate( m.AmbientOcclusion );
	m.Roughness = saturate( m.Roughness );
	m.Metalness = saturate( m.Metalness );
	m.Opacity = saturate( m.Opacity );
	
	m.Normal = TransformNormal( m.Normal, i.vNormalWs, i.vTangentUWs, i.vTangentVWs );
	
	m.WorldTangentU = i.vTangentUWs;
	m.WorldTangentV = i.vTangentVWs;
	m.TextureCoords = i.vTextureCoords.xy;
			
	return ShadingModelStandard::Shade( m );
}

#endif // PS

