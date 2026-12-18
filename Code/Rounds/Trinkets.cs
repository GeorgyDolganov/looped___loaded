namespace LoopedLoaded;

public static class Trinkets
{
	public static IReadOnlyList<TrinketDef> All => Ensure().pool;
	public static IReadOnlyList<TrinketDef> Every => Ensure().every;

	public static TrinketDef Find( string id )
	{
		if ( string.IsNullOrWhiteSpace( id ) )
			return null;

		Ensure().byId.TryGetValue( id, out var card );
		return card;
	}

	public static bool IsWeapon( TrinketDef card )
	{
		if ( card is null || card.Id == "BORE" || Live( card.Requires ).Count > 0 )
			return false;

		// Spike replaces the shot. Nothing else requires it, so the dependent test would file it with gear.
		if ( card.Id == "SPIKE" )
			return true;

		foreach ( var dep in Dependents( card ) )
		{
			if ( dep.InPool )
				return true;
		}

		return false;
	}

	public static IReadOnlyList<TrinketDef> Dependents( TrinketDef card )
	{
		if ( card is null )
			return Array.Empty<TrinketDef>();

		return Ensure().dependents.TryGetValue( card, out var list ) ? list : Array.Empty<TrinketDef>();
	}

	public static IReadOnlyList<TrinketDef> ExcludesOf( TrinketDef card )
	{
		if ( card is null )
			return Array.Empty<TrinketDef>();

		return Ensure().excludes.TryGetValue( card, out var list ) ? list : Array.Empty<TrinketDef>();
	}

	public static string Unlocks( TrinketDef card )
	{
		if ( card is null )
			return "";

		var names = new List<string>();
		foreach ( var dep in Dependents( card ) )
		{
			if ( !dep.InPool || !Present( dep ) )
				continue;

			names.Add( dep.ShownTitle );
		}

		return names.Count == 0 ? "" : string.Join( ", ", names );
	}

	public static bool TooEarly( TrinketDef card, int lap ) => card is not null && card.UnlockLap > 0 && lap < card.UnlockLap;

	public static bool OfferOpen( TrinketDef card, RunLoadout loadout, int lap )
	{
		if ( card is null )
			return false;

		var owned = loadout?.TraitLevel( card ) ?? 0;
		return GameSettings.Traits.RarityOpen( card.RarityAt( owned + 1 ), lap );
	}

	public static int Weight( TrinketDef card, RunLoadout loadout )
	{
		if ( card is null )
			return 0;

		var owned = loadout?.TraitLevel( card ) ?? 0;
		var weight = Math.Max( 0, GameSettings.Traits.RarityWeight( card.RarityAt( owned + 1 ) ) );
		if ( card.OwnedWeight > 0 && owned > 0 )
			return Math.Max( weight, card.OwnedWeight );

		return weight;
	}

	public static bool Blocked( TrinketDef card, RunLoadout loadout )
	{
		if ( card is null || !card.InPool )
			return true;

		if ( loadout is null )
			return false;

		if ( card.IsSkill && !loadout.Has( card ) && ActiveSkills.Owned( loadout ) >= ActiveSkills.SlotCount )
			return true;

		foreach ( var req in Live( card.Requires ) )
		{
			if ( !loadout.Has( req ) )
				return true;
		}

		foreach ( var ex in ExcludesOf( card ) )
		{
			if ( LooseWith( card, ex ) )
				continue;

			if ( loadout.Has( ex ) )
				return true;
		}

		foreach ( var owned in loadout.Owned() )
		{
			if ( LooseWith( owned.Key, card ) )
				continue;

			foreach ( var ex in Live( owned.Key.Excludes ) )
			{
				if ( ex == card || ex.Id == card.Id )
					return true;
			}
		}

		return false;
	}

	public static Color RarityColor( TrinketDef card ) => RarityColor( card?.Rarity ?? Rarity.Common );

	public static Color RarityColor( Rarity rarity ) => rarity switch
	{
		Rarity.Uncommon => new Color( 0.118f, 1f, 0f ),
		Rarity.Rare => new Color( 0f, 0.439f, 0.867f ),
		Rarity.Epic => new Color( 0.639f, 0.208f, 0.933f ),
		_ => new Color( 0.95f, 0.95f, 0.95f )
	};

	public static string Markdown()
	{
		var index = Ensure();
		var text = GameSettings.Text;
		var traits = GameSettings.Traits;
		var lines = new List<string>
		{
			"# Trinkets",
			"",
			"## Globals",
			"",
			"| Field | Value |",
			"| --- | --- |",
			$"| MaxLevel | {traits.MaxLevel} |",
			$"| BaseDamage | {traits.BaseDamage} |",
			$"| MaxBouncesBase | {traits.MaxBouncesBase} |",
			$"| EnergyBase | {Fmt( traits.EnergyBase )} |",
			$"| ReloadBase | {Fmt( traits.ReloadBase )} |",
			$"| ReloadMin | {Fmt( traits.ReloadMin )} |",
			$"| ProjectileRadius | {Fmt( traits.ProjectileRadius )} |",
			$"| DrumCycle | {Fmt( traits.DrumCycle )} |",
			$"| LashWidth | {Fmt( traits.LashWidth )} |",
			"",
			"## Rarities",
			"",
			"| Rarity | Label | Price | Weight | Lap |",
			"| --- | --- | --- | --- | --- |"
		};

		foreach ( var rarity in Enum.GetValues<Rarity>() )
			lines.Add( $"| {rarity} | {text.RarityOf( rarity )} | {traits.RarityPrice( rarity )} | {traits.RarityWeight( rarity )} | {traits.RarityLap( rarity )} |" );

		lines.Add( "" );
		lines.Add( "## Cards" );

		foreach ( var card in index.every )
		{
			lines.Add( "" );
			lines.Add( $"### {card.ShownTitle}" );
			lines.Add( "" );
			lines.Add( "| Field | Value |" );
			lines.Add( "| --- | --- |" );
			lines.Add( $"| Id | {card.Id} |" );
			lines.Add( $"| Entry rarity | {text.RarityOf( card.Rarity )} |" );
			lines.Add( $"| InPool | {(card.InPool ? "yes" : "no")} |" );
			lines.Add( $"| Rarity track | {string.Join( " > ", Enumerable.Range( 1, card.Cap ).Select( tier => text.RarityOf( card.RarityAt( tier ) ) ) )} |" );
			if ( card.CustomPrice )
				lines.Add( $"| Price | {card.Price} |" );
			if ( card.OwnedWeight > 0 )
				lines.Add( $"| OwnedWeight | {card.OwnedWeight} |" );
			if ( card.UnlockLap > 0 )
				lines.Add( $"| UnlockLap | {card.UnlockLap} |" );
			if ( card.Hook != TrinketHook.None )
				lines.Add( $"| Hook | {card.Hook} |" );
			if ( !string.IsNullOrWhiteSpace( card.Blurb ) )
				lines.Add( $"| Blurb | {Escape( card.Blurb )} |" );
			var requires = Live( card.Requires );
			if ( requires.Count > 0 )
				lines.Add( $"| Requires | {string.Join( ", ", requires.Select( item => item.Id ) )} |" );
			var excludes = ExcludesOf( card );
			if ( excludes.Count > 0 )
				lines.Add( $"| Excludes | {string.Join( ", ", excludes.Select( item => item.Id ) )} |" );
			if ( card.Flags is not null )
			{
				foreach ( var flag in card.Flags )
					lines.Add( $"| Flag | {flag} |" );
			}
			if ( card.Mods is null )
				continue;

			foreach ( var mod in card.Mods )
			{
				if ( mod is null )
					continue;

				lines.Add( $"| {mod.Stat} {mod.Op} | {ModText( mod )} |" );
			}
		}

		lines.Add( "" );
		return string.Join( "\n", lines );
	}

	public static bool LooseWith( TrinketDef a, TrinketDef b )
	{
		if ( a is null || b is null )
			return false;

		var mate = a.Id == "ELECTRIFY" ? b.Id : b.Id == "ELECTRIFY" ? a.Id : null;
		return mate is "GHOST" or "BULK" or "FETCH";
	}

	public static void Refresh() => ready = null;

	public static int CatalogStamp()
	{
		var hash = 0;
		foreach ( var card in ResourceLibrary.GetAll<TrinketDef>() )
		{
			if ( card is null )
				continue;

			hash = System.HashCode.Combine( hash, card.ResourcePath, card.Id, (int)card.Skill );
		}

		var fs = FileSystem.Mounted;
		if ( fs is null )
			return hash;

		foreach ( var file in fs.FindFile( "trinkets", "*.trinket", false ) )
			hash = System.HashCode.Combine( hash, file );

		return hash;
	}

	const int LooseRules = 1;
	static int looseRules;
	static Index ready;

	static Index Ensure()
	{
		if ( looseRules != LooseRules )
		{
			looseRules = LooseRules;
			ready = null;
		}

		if ( ready is not null && ready.every.Count > 0 )
			return ready;

		var found = new List<TrinketDef>();
		var seen = new HashSet<TrinketDef>();
		foreach ( var card in ResourceLibrary.GetAll<TrinketDef>() )
		{
			if ( card is not null && seen.Add( card ) )
				found.Add( card );
		}

		var fs = FileSystem.Mounted;
		if ( fs is not null )
		{
			foreach ( var file in fs.FindFile( "trinkets", "*.trinket", false ) )
			{
				var path = $"trinkets/{file}";
				ResourceLibrary.TryGet<TrinketDef>( path, out var card );
				if ( card is not null && seen.Add( card ) )
					found.Add( card );
			}
		}

		found.Sort( ( a, b ) =>
		{
			var skill = (b.IsSkill ? 1 : 0).CompareTo( a.IsSkill ? 1 : 0 );
			if ( skill != 0 )
				return skill;

			var order = a.Sort.CompareTo( b.Sort );
			return order != 0 ? order : string.Compare( a.Id, b.Id, StringComparison.Ordinal );
		} );

		var index = new Index();
		foreach ( var card in found )
		{
			if ( string.IsNullOrWhiteSpace( card.Id ) )
			{
				if ( SourceExists( card ) )
					Log.Warning( $"Trinket is missing an Id ({card.ResourcePath})" );
				continue;
			}

			if ( !Present( card ) )
				continue;

			if ( !index.byId.TryAdd( card.Id, card ) )
			{
				Log.Warning( $"Duplicate trinket id {card.Id}" );
				continue;
			}

			index.every.Add( card );
			if ( card.InPool )
				index.pool.Add( card );

			WarnMissing( card, card.Requires, "requirement" );
			WarnMissing( card, card.Excludes, "exclude" );
			if ( card.Hook == TrinketHook.Pin && !HasRole( card, "nails" ) )
				Log.Warning( $"Trinket {card.Id} Pin hook is missing a nails mod" );
			if ( card.Hook == TrinketHook.Pin && !HasRole( card, "cone" ) )
				Log.Warning( $"Trinket {card.Id} Pin hook is missing a cone mod" );
		}

		foreach ( var card in index.every )
		{
			foreach ( var req in Live( card.Requires ) )
			{
				if ( !index.dependents.TryGetValue( req, out var list ) )
				{
					list = new List<TrinketDef>();
					index.dependents[req] = list;
				}

				list.Add( card );
			}

			foreach ( var ex in Live( card.Excludes ) )
			{
				if ( LooseWith( card, ex ) )
					continue;

				Link( index.excludeSets, card, ex );
				Link( index.excludeSets, ex, card );
			}
		}

		foreach ( var pair in index.dependents )
			pair.Value.Sort( ( a, b ) =>
			{
				var order = a.Sort.CompareTo( b.Sort );
				return order != 0 ? order : string.Compare( a.Id, b.Id, StringComparison.Ordinal );
			} );

		foreach ( var pair in index.excludeSets )
		{
			var list = pair.Value.ToList();
			list.Sort( ( a, b ) =>
			{
				var order = a.Sort.CompareTo( b.Sort );
				return order != 0 ? order : string.Compare( a.Id, b.Id, StringComparison.Ordinal );
			} );
			index.excludes[pair.Key] = list;
		}

		ready = index;
		return index;
	}

	static bool SourceExists( TrinketDef card )
	{
		if ( card is null )
			return false;

		var path = card.ResourcePath;
		if ( string.IsNullOrWhiteSpace( path ) )
			return true;

		var fs = FileSystem.Mounted;
		if ( fs is null )
			return true;

		return fs.FileExists( path );
	}

	static readonly HashSet<string> Files = new( StringComparer.OrdinalIgnoreCase )
	{
		"arc.trinket",
		"backdash.trinket",
		"barrier.trinket",
		"bloom.trinket",
		"bore.trinket",
		"buck.trinket",
		"bulk.trinket",
		"cassette.trinket",
		"dodge.trinket",
		"drum.trinket",
		"electrify.trinket",
		"fetch.trinket",
		"focus.trinket",
		"frenzy.trinket",
		"ghost.trinket",
		"ignorance.trinket",
		"kick.trinket",
		"linger.trinket",
		"pin.trinket",
		"pinball.trinket",
		"ram.trinket",
		"reloader.trinket",
		"repulse.trinket",
		"return.trinket",
		"rico.trinket",
		"rush.trinket",
		"shunt.trinket",
		"spike.trinket",
		"slug.trinket",
		"stun.trinket",
		"reroll.trinket",
		"turret.trinket",
		"warhead.trinket"
	};

	static bool Present( TrinketDef card )
	{
		if ( card is null )
			return false;

		var name = Leaf( card.ResourcePath );
		if ( name is not null && Files.Contains( name ) )
			return true;

		if ( !Game.IsEditor )
			return false;

		if ( string.IsNullOrWhiteSpace( card.ResourcePath ) )
			return true;

		var fs = FileSystem.Mounted;
		if ( fs is null )
			return true;

		return fs.FileExists( card.ResourcePath );
	}

	static string Leaf( string path )
	{
		if ( string.IsNullOrWhiteSpace( path ) )
			return null;

		path = path.Replace( '\\', '/' );
		var slash = path.LastIndexOf( '/' );
		var name = slash >= 0 ? path[(slash + 1)..] : path;
		if ( name.EndsWith( "_c", StringComparison.OrdinalIgnoreCase ) )
			name = name[..^2];

		return name;
	}

	static void Link( Dictionary<TrinketDef, HashSet<TrinketDef>> map, TrinketDef card, TrinketDef other )
	{
		if ( card is null || other is null || card == other )
			return;

		if ( !map.TryGetValue( card, out var set ) )
		{
			set = new HashSet<TrinketDef>();
			map[card] = set;
		}

		set.Add( other );
	}

	static void WarnMissing( TrinketDef card, List<TrinketDef> list, string label )
	{
		if ( list is null )
			return;

		foreach ( var item in list )
		{
			if ( item is null )
				Log.Warning( $"Trinket {card.Id} has a missing {label}" );
		}
	}

	static bool HasRole( TrinketDef card, string role )
	{
		if ( card.Mods is null )
			return false;

		foreach ( var mod in card.Mods )
		{
			if ( mod is not null && mod.Role == role )
				return true;
		}

		return false;
	}

	internal static List<TrinketDef> Live( List<TrinketDef> list )
	{
		var live = new List<TrinketDef>();
		if ( list is null )
			return live;

		foreach ( var item in list )
		{
			if ( item is not null )
				live.Add( item );
		}

		return live;
	}

	static string ModText( TrinketMod mod )
	{
		var body = mod.Growth switch
		{
			ModGrowth.Tiers => TierText( mod.Tiers ),
			ModGrowth.Linear => $"{Fmt( mod.Value )} x rarity step",
			ModGrowth.TraitRatio => $"{Fmt( mod.Value )} x rarity ratio",
			ModGrowth.PerRemoved => $"{Fmt( mod.Value )} per removed",
			_ => Fmt( mod.Value )
		};
		if ( MathF.Abs( mod.Bias ) > 0.0001f )
			body += $" bias {Fmt( mod.Bias )}";
		if ( mod.ByHook )
			body += " hook";
		if ( mod.Passive )
			body += " passive";
		body += $" @{mod.Order}";
		return body;
	}

	static string TierText( TraitTiers tiers )
	{
		if ( tiers is null )
			return "0";

		var text = $"{Fmt( tiers.Level1 )} / {Fmt( tiers.Level2 )} / {Fmt( tiers.Level3 )}";
		if ( MathF.Abs( tiers.Level4 ) > 0.0001f )
			text += $" / {Fmt( tiers.Level4 )}";
		return text;
	}

	static string Fmt( float value )
	{
		if ( MathF.Abs( value - MathF.Round( value ) ) < 0.001f )
			return ((int)MathF.Round( value )).ToString();

		return value.ToString( "0.##", System.Globalization.CultureInfo.InvariantCulture );
	}

	static string Escape( string value ) => value.Replace( "|", "\\|" ).Replace( "\n", " " );

	sealed class Index
	{
		public readonly Dictionary<string, TrinketDef> byId = new();
		public readonly List<TrinketDef> every = new();
		public readonly List<TrinketDef> pool = new();
		public readonly Dictionary<TrinketDef, List<TrinketDef>> dependents = new();
		public readonly Dictionary<TrinketDef, HashSet<TrinketDef>> excludeSets = new();
		public readonly Dictionary<TrinketDef, List<TrinketDef>> excludes = new();
	}
}
