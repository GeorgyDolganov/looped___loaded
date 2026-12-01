namespace LoopedLoaded;

public sealed class GameLoop : Component
{
	[Property] public ArenaBuilder Arena { get; set; }
	[Property] public RingRunner Runner { get; set; }
	[Property] public PlayerAim Aim { get; set; }
	[Property] public RoundInventory Inventory { get; set; }
	[Property] public CityBoard City { get; set; }
	[Property] public float LostRoundMinArc { get; set; } = 460f;
	[Property] public float NoticeDuration { get; set; } = 4f;
	[Property] public int MaxHealth { get; set; } = 3;
	public RunPhase Phase { get; private set; } = RunPhase.Menu;
	public bool InCity => Phase == RunPhase.City || Phase == RunPhase.Won;
	public bool InMenu => Phase == RunPhase.Menu;
	public RunLocation Location { get; private set; } = RunLocation.Glass;
	public int LocationIndex => Locations.Index( Location );
	public bool HasNextRing => !Locations.IsLast( Location );
	public string LocationCode => Locations.Code( Location );
	public string LocationRule => Locations.Rule( Location );
	public string BossName => Locations.Boss( Location );
	public string NextRingCode => Locations.Code( Locations.Next( Location ) );
	public string NextRingRule => Locations.Rule( Locations.Next( Location ) );
	public bool Talking => talk.Active;
	public bool Halted => Paused || Talking;
	public string TalkText => talk.Shown;
	public bool TalkReady => talk.LineDone;
	public float TalkMouth => talk.Mouth;
	public int TalkCursor => talk.Cursor;
	public bool WantsUiCursor => InMenu || Halted || Phase == RunPhase.DecideLap || Phase == RunPhase.DecideRing || Phase == RunPhase.PickTrait || Phase == RunPhase.Dead || Phase == RunPhase.Extracted || Phase == RunPhase.Won;
	public bool CanPause => !InMenu && !Halted && (Phase == RunPhase.Playing || Phase == RunPhase.City || Phase == RunPhase.DecideLap || Phase == RunPhase.DecideRing || Phase == RunPhase.PickTrait);
	public bool BlocksShot => Time.Now < uiClickUntil;
	public ArenaGeometry Geometry => Arena.Geometry;
	public List<Enemy> Enemies { get; } = new();
	public List<EnemyShot> Shots { get; } = new();
	public List<LensShield> Shields { get; } = new();
	public List<BonePickup> Bones { get; } = new();
	public List<GibChunk> Gibs { get; } = new();
	readonly List<Enemy> retired = new();
	readonly List<Enemy> corpses = new();
	int enemyScan;

	public MenuPage MenuView { get; private set; } = MenuPage.Title;
	public MenuChoice MenuFocus { get; private set; } = MenuChoice.Continue;
	public SettingRow SettingCursor { get; private set; } = SettingRow.Graphics;
	public int CollectionIndex { get; private set; }
	public const int CollectionColumns = 8;
	static readonly MenuChoice[] MenuOrder = { MenuChoice.Continue, MenuChoice.Upgrades, MenuChoice.Saves, MenuChoice.Collection, MenuChoice.Settings, MenuChoice.Quit };
	public static readonly SettingRow[] SettingOrder = { SettingRow.Graphics, SettingRow.Music, SettingRow.Sfx, SettingRow.Shake };
	public int ActiveSlot { get; private set; }
	public int SaveCursor { get; private set; }
	readonly GameSave[] slotCache = new GameSave[SaveStore.Slots];
	bool savesLoaded;
	public bool Paused { get; private set; }
	public bool IsFrozen => Halted || Phase != RunPhase.Playing;

	TextConfig T => GameSettings.Text;
	public string Notice { get; private set; } = "AIM. FIRE.";
	public float NoticeAge => Time.Now - noticeAt;
	public bool NoticeVisible => NoticeAge < MathF.Max( NoticeDuration, 4f );

	public int Lap { get; private set; } = 1;
	public bool SacrificeUnlocked { get; private set; }
	public bool SacrificeIntroShown { get; private set; }
	bool sacrificeIntroPending;
	int layoutSeed;
	public float LapFraction => Phase == RunPhase.DecideLap ? 1f : Runner.IsValid() ? Runner.LapFraction : 0f;
	public int Stash { get; private set; }
	public int RunBiomass => ScaleReward( Math.Max( 0, Stash ) );
	public int HeartMax => MaxHealth + (City.IsValid() ? City.Stats().BonusHealth : 0);

	public static bool CheatDodge { get; set; }

	public float DodgeChance
	{
		get
		{
			if ( CheatDodge )
				return 1f;

			if ( !Inventory.IsValid() )
				return 0f;

			return Math.Clamp( Inventory.Loadout.Recipe().Dodge, 0f, 0.95f );
		}
	}
	public int Health { get; private set; }
	public float PainYaw { get; private set; }
	public float HurtAmount => Math.Clamp( 1f - (Time.Now - lastHurtAt) / GameSettings.Run.HurtFlash, 0f, 1f );
	public bool Invulnerable => Time.Now < invulnUntil;
	public bool BarrierUp => Time.Now < barrierUntil;

	public float BarrierLeft => MathF.Max( 0f, barrierUntil - Time.Now );
	public bool DodgeBlocked { get; private set; }

	public void RaiseBarrier( float seconds )
	{
		var wasUp = BarrierUp;
		barrierUntil = Time.Now + MathF.Max( 0.05f, seconds );
		if ( !wasUp )
			BarrierAura.Spawn( this );
	}
	public float DodgeAmount => Math.Clamp( 1f - (Time.Now - lastDodgeAt) / DodgeFlash.Duration, 0f, 1f );
	public bool DodgeGuard => Invulnerable && lastDodgeAt > lastHurtAt;
	public float DodgeYaw { get; private set; }
	public int Dodges { get; private set; }
	public int Kills { get; private set; }
	public int Scrap { get; private set; }
	public int ShotsFired { get; private set; }
	public int Catches { get; private set; }
	public int Losses { get; private set; }
	public int ExtractedRounds { get; private set; }
	public int ExtractedBiomass { get; private set; }
	public int ExtractOffer => QuoteExtract().Biomass;
	public int BurnedRounds { get; private set; }
	public int ReturnedBiomass { get; private set; }
	public int BestExtract { get; private set; }
	public int Runs { get; private set; }
	public int FedBiomass { get; private set; }
	public int Ascend { get; private set; }
	public int WinNeed => Progression.WinNeed( Ascend );
	public int ScaleHealth( int hp ) => Ascend <= 0 ? hp : Progression.Whole( hp * Progression.AscendHealth( Ascend ) );
	int ScaleReward( int value ) => Ascend <= 0 || value <= 0 ? value : Progression.Whole( value * Progression.AscendReward( Ascend ) );
	public float RunTime => Time.Now - runStartedAt;

	public IReadOnlyList<ShopOffer> Offers => offers;
	public int OfferStamp
	{
		get
		{
			var hash = offers.Count;
			foreach ( var offer in offers )
				hash = System.HashCode.Combine( hash, offer.Trait?.Id, offer.Bought, TraitLocked( offer.Trait ), offer.Held );

			return hash;
		}
	}
	public bool StarterPick => starterPick && Phase == RunPhase.PickTrait;
	public int ShopBuyAllCost => Phase == RunPhase.PickTrait && !StarterPick ? RemainingOfferCost() : 0;
	public int ShopRefreshCost => Math.Max( 1, GameSettings.Traits.RefreshPrice ) + shopRefreshUses * Math.Max( 0, GameSettings.Traits.RefreshStep );
	public int ShopLockCost => Math.Max( 0, GameSettings.Traits.LockPrice );
	public bool ShopRefreshFree => !freeRefreshSpent && Phase == RunPhase.PickTrait && !starterPick && OwnsReroll();
	public bool ShopHasBundle => Phase == RunPhase.PickTrait && OpenOfferCount() >= 2;
	public bool ShopCanBuyAll => ShopHasBundle && Scrap >= ShopBuyAllCost && ShopBuyAllCost > 0;

	public float Threat => Progression.Threat( Lap, LocationIndex );
	public bool InBossFight { get; private set; }
	public bool HasBossOffer => !InBossFight && Lap >= GameSettings.Run.BossOfferLap;
	public bool CanSkipLap
	{
		get
		{
			if ( Phase != RunPhase.Playing || InBossFight || Paused || !Runner.IsValid() )
				return false;

			foreach ( var enemy in Enemies )
			{
				if ( enemy.IsValid() && enemy.Alive )
					return false;
			}

			return true;
		}
	}
	public int BossHealth
	{
		get
		{
			foreach ( var enemy in Enemies )
			{
				if ( enemy.IsValid() && enemy.Alive && Locations.IsBoss( enemy.Kind ) )
					return enemy.Health;
			}

			return 0;
		}
	}
	public int BossMaxHealth
	{
		get
		{
			foreach ( var enemy in Enemies )
			{
				if ( enemy.IsValid() && enemy.Alive && Locations.IsBoss( enemy.Kind ) )
					return enemy.MaxHealth;
			}

			return ScaleHealth( Progression.BossHealth( Lap, LocationIndex ) );
		}
	}

	float noticeAt = -99f;
	float runStartedAt;
	float invulnUntil;
	float barrierUntil;
	float lastHurtAt = -99f;
	float lastDodgeAt = -99f;
	float armorNoticeAt = -99f;
	float boneSoundAt = -99f;
	int boneNoticeSum;
	float pauseStartedAt;
	float uiClickUntil;
	bool pendingBoss;
	int shopRefreshUses;
	bool freeRefreshSpent;
	bool starterPick;
	readonly List<ShopOffer> offers = new();
	static readonly string[] OfferSlots = { "Slot1", "Slot2", "Slot3", "Slot4", "Slot5", "Slot6", "Slot7", "Slot8", "Slot9" };
	bool bossWon;
	bool skipHinted;
	float dashCoachUntil;
	public bool DashCoach => Phase == RunPhase.Playing && Time.Now < dashCoachUntil;
	bool feedClosedOnDeath;
	public int BestLine { get; private set; } = -1;
	readonly ProgressTrack progress = new();
	readonly EkkeTalk talk = new();
	float talkStartedAt;
	public bool HasTask => progress.HasCurrent;
	public string TaskTitle => progress.Current?.Title ?? "";
	public string TaskBlurb => progress.Current?.Blurb ?? "";
	public string TaskStamp => progress.Stamp;
	public IReadOnlyList<ProgressStep> CompletedTasks => progress.CompletedSteps;
	public int TaskDone => progress.CompletedSteps.Count;
	public int TaskTotal => ProgressTrack.Total;

	public bool SlotHasProgress( int index )
	{
		var save = SlotInfo( index );
		return save is not null && save.HasProgress;
	}

	public string SlotBiomass( int index )
	{
		var save = SlotInfo( index );
		if ( save is null || !save.HasProgress )
			return T.Saves.Empty;

		return T.F( "TOTAL BIOMASS {0}", save.FedBiomass );
	}

	public string SlotOrgans( int index )
	{
		var save = SlotInfo( index );
		if ( save is null || !save.HasProgress )
			return "";

		return T.F( "{0} ORGANS", save.BuildingCount );
	}

	public string SlotBlurb( int index ) => SlotHasProgress( index ) ? SlotBiomass( index ) + SlotOrgans( index ) : SlotBiomass( index );

	public bool HasActiveSave => SlotInfo( ActiveSlot ) is not null && SlotInfo( ActiveSlot ).HasProgress;

	public bool SlotExists( int index ) => SaveStore.Exists( index );

	public GameSave SlotInfo( int index )
	{
		if ( index < 0 || index >= slotCache.Length )
			return null;

		return slotCache[index];
	}

	public void HighlightSave( int index )
	{
		SaveCursor = Math.Clamp( index, 0, SaveStore.Slots - 1 );
		ArenaSounds.MenuMove();
	}

	public void RestoreSaves()
	{
		if ( savesLoaded )
			return;

		savesLoaded = true;
		ActiveSlot = SaveStore.LastSlot();
		SaveCursor = ActiveSlot;
		RefreshSaves();
		ApplySave( SlotInfo( ActiveSlot ) );
	}

	public void Autosave()
	{
		if ( !City.IsValid() )
			return;

		var save = City.Capture( BestExtract, BestLine );
		save.FedBiomass = FedBiomass;
		save.Runs = Runs;
		save.Ascend = Ascend;
		save.SacrificeUnlocked = SacrificeUnlocked;
		save.SacrificeIntroShown = SacrificeIntroShown;
		save.Tasks = progress.Capture();
		save.Talks = talk.Capture();
		if ( !save.HasProgress && save.Talks.Count == 0 && !SaveStore.Exists( ActiveSlot ) )
			return;

		if ( SaveStore.Write( ActiveSlot, save ) )
			slotCache[ActiveSlot] = save;
	}

	public void OpenSaves()
	{
		Autosave();
		RefreshSaves();
		SaveCursor = ActiveSlot;
		MenuView = MenuPage.Saves;
		ArenaSounds.MenuOk();
	}

	public void CloseSaves()
	{
		MenuView = MenuPage.Title;
		ArenaSounds.MenuOk();
	}

	public void UseSave( int index )
	{
		index = Math.Clamp( index, 0, SaveStore.Slots - 1 );
		Autosave();
		ActiveSlot = index;
		SaveStore.SetLastSlot( ActiveSlot );
		ApplySave( SaveStore.Read( ActiveSlot ) );
		RefreshSaves();
		CloseSaves();
	}

	public void DeleteSave( int index )
	{
		index = Math.Clamp( index, 0, SaveStore.Slots - 1 );
		if ( !SaveStore.Exists( index ) )
		{
			ArenaSounds.Deny();
			return;
		}

		if ( !SaveStore.Delete( index ) )
		{
			ArenaSounds.Deny();
			return;
		}
		if ( index == ActiveSlot )
			WipeCampaign();

		RefreshSaves();
		ArenaSounds.MenuBack();
		Announce( T.F( T.Announce.SlotDeleted, index + 1 ) );
	}

	void ApplySave( GameSave save )
	{
		talk.Clear();
		talkStartedAt = 0f;

		if ( save is null || !save.HasProgress )
		{
			WipeCampaign();
			if ( save is not null && save.Version >= 3 )
				talk.Apply( save.Talks );
			return;
		}

		BestExtract = save.BestExtract;
		BestLine = save.BestLine;
		Runs = Math.Max( 0, save.Runs );
		Ascend = Math.Max( 0, save.Ascend );
		SacrificeUnlocked = save.SacrificeUnlocked || save.SacrificeUsed;
		SacrificeIntroShown = save.SacrificeIntroShown;
		City?.Apply( save );
		FedBiomass = Math.Max( save.FedBiomass, City.IsValid() ? City.Warehouse : save.Warehouse );
		progress.Apply( save.Tasks, City, BestLine, BestExtract );
		if ( save.Version < 3 )
			talk.SeedAll();
		else
			talk.Apply( save.Talks );
	}

	void RefreshSaves()
	{
		for ( var i = 0; i < SaveStore.Slots; i++ )
			slotCache[i] = SaveStore.Read( i );
	}

	public void Announce( string text )
	{
		Notice = TextConfig.Shown( text );
		noticeAt = Time.Now;
		boneNoticeSum = 0;
	}

	public void NoteProgress( ProgressGoal goal, RunLocation location = default )
	{
		progress.Note( goal, location );
		if ( goal == ProgressGoal.PlaceFrame )
			Say( "frame" );
		else if ( goal == ProgressGoal.WorkOrgan )
			Say( "organ" );
	}

	public void Say( string id, params object[] args ) => StartTalk( id, false, args );

	public void PreviewTalk( string id )
	{
		if ( T.TalkLines( id ).Count == 0 )
		{
			Log.Warning( $"ekke_say: unknown '{id}'" );
			return;
		}

		var arg = id == "altar" ? (object)WinNeed : BossName;
		StartTalk( id, true, arg );
	}

	public void ResetTalk()
	{
		talk.ClearSeen();
		Autosave();
		Log.Info( "ekke_reset: this slot will hear EKKE again" );
	}

	public void AdvanceTalk()
	{
		if ( !Talking )
			return;

		NoteUiClick();
		if ( talk.Advance() )
			EndTalk();
	}

	public void SkipTalk()
	{
		if ( !talk.Skip() )
			return;

		EndTalk();
	}

	void StartTalk( string id, bool force, params object[] args )
	{
		var raw = T.TalkLines( id );
		if ( raw.Count == 0 )
			return;

		var lines = new string[raw.Count];
		for ( var i = 0; i < raw.Count; i++ )
			lines[i] = T.F( raw[i], args );

		var was = Talking;
		if ( !talk.Once( id, lines, force ) )
			return;

		if ( !was )
			talkStartedAt = Time.Now;
	}

	void EndTalk()
	{
		var elapsed = talkStartedAt > 0f ? Time.Now - talkStartedAt : 0f;
		talkStartedAt = 0f;
		if ( elapsed > 0f )
			ShiftClocks( elapsed );

		NoteUiClick();
		Autosave();
	}

	void TickTalk()
	{
		Mouse.CursorType = "pointer";
		talk.Tick( RealTime.Delta );

		if ( PressedEscape() )
		{
			SkipTalk();
			return;
		}

		if ( Input.Pressed( "Jump" ) || Input.Pressed( "MenuSelect" ) || Input.Pressed( "Attack1" ) )
			AdvanceTalk();
	}

	public void ShowMenu()
	{
		City?.ClearShots();
		ClearCombat();

		if ( Inventory.IsValid() )
			Inventory.ChamberAll();

		if ( Runner.IsValid() )
		{
			Runner.GameObject.Enabled = true;
			Runner.ResetToStart( Arena.IsValid() ? Arena.StartAngle : MathF.PI * 0.5f );
		}

		City?.SetVisible( false );
		Location = Locations.Start;
		if ( Arena.IsValid() )
			Arena.ApplyLocation( Location );
		Phase = RunPhase.Menu;
		pendingBoss = false;
		bossWon = false;
		InBossFight = false;
		lastHurtAt = -99f;
		lastDodgeAt = -99f;
		PainYaw = 0f;
		invulnUntil = 0f;
		barrierUntil = 0f;
		ClearPause();
		MenuView = MenuPage.Title;
		MenuFocus = MenuChoice.Continue;
		Autosave();
		if ( Arena.IsValid() )
			Arena.ClearGeneratedLayout();
		ArenaSounds.MenuOpen();
	}

	public void BeginVisit()
	{
		if ( HasActiveSave )
			ShowMenu();
		else
			Restart();
	}

	public void OpenCityFromMenu()
	{
		if ( !HasActiveSave )
		{
			Restart();
			return;
		}

		EnterCity( false );
	}

	public void QuitGame()
	{
		Autosave();
		Game.Close();
	}

	static bool PressedEscape()
	{
		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			return true;
		}

		return Input.Pressed( "Menu" );
	}

	public int OrganCount => City.IsValid() ? City.OccupiedPlots : 0;

	public void FocusMenu( MenuChoice item )
	{
		if ( MenuFocus == item )
			return;

		MenuFocus = item;
		ArenaSounds.MenuMove();
	}

	public void ActivateMenu( MenuChoice item )
	{
		MenuFocus = item;

		switch ( item )
		{
			case MenuChoice.Continue:
				Restart();
				return;
			case MenuChoice.Upgrades:
				OpenCityFromMenu();
				return;
			case MenuChoice.Saves:
				OpenSaves();
				return;
			case MenuChoice.Collection:
				OpenCollection();
				return;
			case MenuChoice.Settings:
				OpenSettings();
				return;
			default:
				QuitGame();
				return;
		}
	}

	public void OpenSettings()
	{
		UserSettings.Load();
		SettingCursor = SettingRow.Graphics;
		MenuView = MenuPage.Settings;
		ArenaSounds.MenuOk();
	}

	public void CloseSettings()
	{
		MenuView = MenuPage.Title;
		MenuFocus = MenuChoice.Settings;
		ArenaSounds.MenuBack();
	}

	public void OpenCollection()
	{
		Trinkets.Refresh();
		CollectionIndex = 0;
		MenuView = MenuPage.Collection;
		ArenaSounds.MenuOk();
	}

	public void CloseCollection()
	{
		MenuView = MenuPage.Title;
		MenuFocus = MenuChoice.Collection;
		ArenaSounds.MenuBack();
	}

	public void FocusCollection( int index )
	{
		var count = Trinkets.Every.Count;
		if ( count == 0 )
			return;

		index = Math.Clamp( index, 0, count - 1 );
		if ( CollectionIndex == index )
			return;

		CollectionIndex = index;
		ArenaSounds.MenuMove();
	}

	void MoveCollection( int delta )
	{
		var count = Trinkets.Every.Count;
		if ( count == 0 )
			return;

		var index = Math.Clamp( CollectionIndex, 0, count - 1 );
		var next = index + delta;
		if ( next >= count && delta == CollectionColumns && index / CollectionColumns < (count - 1) / CollectionColumns )
			next = count - 1;

		if ( next < 0 || next >= count )
		{
			ArenaSounds.Deny();
			return;
		}

		CollectionIndex = next;
		ArenaSounds.MenuMove();
	}

	void TickCollection()
	{
		if ( Input.Pressed( "MenuUp" ) || Input.Pressed( "Forward" ) )
		{
			MoveCollection( -CollectionColumns );
			return;
		}

		if ( Input.Pressed( "MenuDown" ) || Input.Pressed( "Backward" ) )
		{
			MoveCollection( CollectionColumns );
			return;
		}

		if ( Input.Pressed( "MenuLeft" ) || Input.Pressed( "Left" ) )
		{
			MoveCollection( -1 );
			return;
		}

		if ( Input.Pressed( "MenuRight" ) || Input.Pressed( "Right" ) )
		{
			MoveCollection( 1 );
			return;
		}

		if ( PressedEscape() || Input.Pressed( "MenuSelect" ) || Input.Pressed( "Jump" ) )
			CloseCollection();
	}

	public void HighlightSetting( SettingRow row )
	{
		if ( SettingCursor == row )
			return;

		SettingCursor = row;
		ArenaSounds.MenuMove();
	}

	public void NudgeSetting( SettingRow row, int delta )
	{
		SettingCursor = row;

		if ( UserSettings.Nudge( row, delta ) )
		{
			if ( row == SettingRow.Graphics )
				GraphicsApply.Push( Scene );

			ArenaSounds.MenuMove();
		}
		else
			ArenaSounds.Deny();
	}

	public bool SetSetting( SettingRow row, int steps )
	{
		SettingCursor = row;

		if ( !UserSettings.Set( row, steps * 0.1f ) )
			return false;

		ArenaSounds.MenuOk();
		return true;
	}

	void StepSettings( int delta )
	{
		var rows = SettingOrder;
		var index = Array.IndexOf( rows, SettingCursor );
		if ( index < 0 )
			index = 0;

		index = (index + delta + rows.Length) % rows.Length;
		HighlightSetting( rows[index] );
	}

	void TickSettings()
	{
		if ( Input.Pressed( "MenuUp" ) || Input.Pressed( "Forward" ) )
		{
			StepSettings( -1 );
			return;
		}

		if ( Input.Pressed( "MenuDown" ) || Input.Pressed( "Backward" ) )
		{
			StepSettings( 1 );
			return;
		}

		if ( Input.Pressed( "MenuLeft" ) || Input.Pressed( "Left" ) )
		{
			NudgeSetting( SettingCursor, -1 );
			return;
		}

		if ( Input.Pressed( "MenuRight" ) || Input.Pressed( "Right" ) )
		{
			NudgeSetting( SettingCursor, 1 );
			return;
		}

		if ( PressedEscape() || Input.Pressed( "MenuSelect" ) || Input.Pressed( "Jump" ) )
			CloseSettings();
	}

	void StepMenu( int delta )
	{
		var index = Array.IndexOf( MenuOrder, MenuFocus );
		if ( index < 0 )
			index = 0;

		for ( var n = 0; n < MenuOrder.Length; n++ )
		{
			index = (index + delta + MenuOrder.Length) % MenuOrder.Length;
			if ( MenuOrder[index] != MenuChoice.Upgrades || HasActiveSave )
				break;
		}

		FocusMenu( MenuOrder[index] );
	}

	void TickMenu()
	{
		Mouse.CursorType = "pointer";

		if ( MenuView == MenuPage.Saves )
		{
			TickSaves();
			return;
		}

		if ( MenuView == MenuPage.Settings )
		{
			TickSettings();
			return;
		}

		if ( MenuView == MenuPage.Collection )
		{
			TickCollection();
			return;
		}

		if ( Input.Pressed( "MenuUp" ) || Input.Pressed( "Forward" ) )
		{
			StepMenu( -1 );
			return;
		}

		if ( Input.Pressed( "MenuDown" ) || Input.Pressed( "Backward" ) )
		{
			StepMenu( 1 );
			return;
		}

		if ( Input.Pressed( "MenuSelect" ) || Input.Pressed( "Jump" ) )
		{
			ActivateMenu( MenuFocus );
			return;
		}

		if ( Input.Pressed( "Slot1" ) )
		{
			ActivateMenu( MenuChoice.Continue );
			return;
		}

		if ( Input.Pressed( "Slot2" ) )
		{
			if ( HasActiveSave )
				ActivateMenu( MenuChoice.Upgrades );
			return;
		}

		if ( Input.Pressed( "Slot3" ) )
		{
			ActivateMenu( MenuChoice.Saves );
			return;
		}

		if ( Input.Pressed( "Slot4" ) )
		{
			ActivateMenu( MenuChoice.Settings );
			return;
		}

		if ( Input.Pressed( "Slot5" ) )
		{
			ActivateMenu( MenuChoice.Quit );
			return;
		}

		if ( PressedEscape() )
			QuitGame();
	}

	void TickSaves()
	{
		for ( var i = 0; i < SaveStore.Slots; i++ )
		{
			if ( !Input.Pressed( $"Slot{i + 1}" ) )
				continue;

			SaveCursor = i;
			ArenaSounds.MenuMove();
		}

		if ( Input.Pressed( "Jump" ) )
		{
			UseSave( SaveCursor );
			return;
		}

		if ( Input.Pressed( "Reload" ) )
		{
			DeleteSave( SaveCursor );
			return;
		}

		if ( PressedEscape() )
			CloseSaves();
	}

	public void NoteUiClick() => uiClickUntil = Time.Now + 0.15f;

	public void TogglePause()
	{
		if ( Paused )
			Resume();
		else
			Pause();
	}

	public void Pause()
	{
		if ( Halted || InMenu )
			return;

		Paused = true;
		pauseStartedAt = Time.Now;
		Mouse.CursorType = "pointer";
		ArenaSounds.MenuOpen();
	}

	public void Resume()
	{
		if ( !Paused )
			return;

		ShiftClocks( Time.Now - pauseStartedAt );
		ClearPause();
		Mouse.CursorType = "crosshair";
		ArenaSounds.MenuOk();
	}

	void ClearPause()
	{
		Paused = false;
		pauseStartedAt = 0f;
	}

	void TickPause()
	{
		Mouse.CursorType = "pointer";

		if ( PressedEscape() || Input.Pressed( "Jump" ) || Input.Pressed( "Slot1" ) )
		{
			Resume();
			return;
		}

		if ( Input.Pressed( "Slot2" ) )
		{
			ShowMenu();
			return;
		}

		if ( Input.Pressed( "Slot3" ) )
			QuitGame();
	}

	void ShiftClocks( float dt )
	{
		if ( dt <= 0f )
			return;

		noticeAt += dt;
		runStartedAt += dt;
		lastHurtAt += dt;
		lastDodgeAt += dt;
		armorNoticeAt += dt;
		if ( dashCoachUntil > 0f )
			dashCoachUntil += dt;
		if ( invulnUntil > 0f )
			invulnUntil += dt;
		if ( barrierUntil > 0f )
			barrierUntil += dt;

		Runner?.ShiftTime( dt );

		foreach ( var enemy in Enemies )
		{
			if ( !enemy.IsValid() )
				continue;

			enemy.ShiftTime( dt );
			enemy.GetComponent<ArenaBoss>()?.ShiftTime( dt );
			enemy.GetComponent<ArenaLens>()?.ShiftTime( dt );
		}

		foreach ( var shot in Shots )
		{
			if ( shot.IsValid() )
				shot.ShiftTime( dt );
		}

		foreach ( var bone in Bones )
		{
			if ( bone.IsValid() )
				bone.ShiftTime( dt );
		}
	}

	public void ForgetSacrificeStart()
	{
		if ( City.IsValid() )
			City.RestoreSacrifice();

		if ( Phase is not (RunPhase.Playing or RunPhase.DecideLap or RunPhase.DecideRing or RunPhase.PickTrait) )
			return;

		Lap = 1;
		if ( !Runner.IsValid() )
			return;

		Runner.ResetLap( Arena.IsValid() ? Arena.StartAngle : MathF.PI * 0.5f );
		Runner.ApplyPace( 1 );
	}

	void NoteSacrificeUnlock()
	{
		if ( SacrificeUnlocked || Lap < Math.Max( 1, GameSettings.City.SacrificeUnlockLap ) )
			return;

		SacrificeUnlocked = true;
		Autosave();
	}

	void TrySacrificeIntro()
	{
		if ( SacrificeIntroShown || !SacrificeUnlocked )
			return;

		if ( City.IsValid() && City.SacrificeUsed )
			return;

		if ( Lap < Math.Max( 1, GameSettings.City.SacrificeUnlockLap ) )
			return;

		SacrificeIntroShown = true;
		sacrificeIntroPending = true;
		Autosave();
	}

	public bool TakeSacrificeIntro()
	{
		if ( !sacrificeIntroPending )
			return false;

		sacrificeIntroPending = false;
		return true;
	}

	public void Restart()
	{
		Runs++;
		Autosave();

		City?.ClearShots();
		ClearCombat();

		if ( Inventory.IsValid() )
			Inventory.ResetLoadout();

		var startLap = City.IsValid() && City.SacrificeUsed
			? Math.Max( 1, GameSettings.City.SacrificeLap )
			: 1;
		var startAngle = Arena.IsValid() ? Arena.StartAngle : MathF.PI * 0.5f;

		if ( Runner.IsValid() )
		{
			Runner.GameObject.Enabled = true;
			Runner.ResetToStart( startAngle );
			if ( startLap > 1 )
				Runner.JumpToLap( startLap, startAngle );
			Runner.ApplyPace( startLap );
		}

		Phase = RunPhase.Playing;
		Health = HeartMax;
		if ( City.IsValid() )
		{
			var stats = City.Stats();
			if ( Runner.IsValid() )
			{
				Runner.ApplyCity( stats );
				Runner.ApplyPace( startLap );
			}

			if ( Inventory.IsValid() )
			{
				Inventory.ResetLoadout();
				Inventory.Loadout.BonusDamage = stats.BonusDamage;
				if ( startLap > 1 )
					Inventory.GrowMag( startLap - 1 );
			}

			City.SetVisible( false );
		}
		Kills = 0;
		Scrap = 0;
		ResetShopRefresh();
		ShotsFired = 0;
		Catches = 0;
		Losses = 0;
		Stash = 1;
		Lap = startLap;
		NoteSacrificeUnlock();
		Location = Locations.Start;
		if ( Arena.IsValid() )
			Arena.ApplyLocation( Location );
		layoutSeed = Game.Random.Int( 1, int.MaxValue - 1 );
		ExtractedRounds = 0;
		ExtractedBiomass = 0;
		BurnedRounds = 0;
		ReturnedBiomass = 0;
		feedClosedOnDeath = false;
		invulnUntil = 0f;
		barrierUntil = 0f;
		lastHurtAt = -99f;
		lastDodgeAt = -99f;
		Dodges = 0;
		PainYaw = 0f;
		pendingBoss = false;
		InBossFight = false;
		bossWon = false;
		skipHinted = false;
		dashCoachUntil = 0f;
		ClearPause();
		if ( Arena.IsValid() )
		{
			Geometry.CoreSolid = true;
			Geometry.ClearBossWalls();
		}
		runStartedAt = Time.Now;

		BeginTraitPick( true );
		Mouse.CursorType = "pointer";
	}

	public void RegisterKill( EnemyKind kind, Vector2 origin )
	{
		Kills++;
		var gain = ScaleReward( Progression.KillScrap( kind, Lap, LocationIndex ) );
		if ( gain > 0 )
			BonePickup.Spill( this, origin, gain );
	}

	public void KeepScrap( int value )
	{
		if ( value <= 0 )
			return;

		Scrap += value;
	}

	public void CollectBone( int value, Vector3 world )
	{
		if ( value <= 0 )
			return;

		Scrap += value;
		if ( Time.Now >= boneSoundAt )
		{
			boneSoundAt = Time.Now + 0.05f;
			ArenaSounds.Pickup( world );
		}

		ImpactFlash.Spawn( Scene, world, BonePickup.Tint, 0.42f );
		if ( !NoticeVisible )
			boneNoticeSum = 0;

		boneNoticeSum += value;
		var sum = boneNoticeSum;
		Announce( T.F( T.Announce.ScrapGain, sum ) );
		boneNoticeSum = sum;
		Say( "bones" );
	}

	public void NoteShot()
	{
		ShotsFired++;
		NoteProgress( ProgressGoal.FireShot );
	}

	public void NoteCatch()
	{
		Catches++;
	}

	public Vector2 SnapToTrack( Vector2 from )
	{
		if ( !Arena.IsValid() )
			return from;

		var track = Geometry.TrackRadius;
		var ang = from.LengthSquared > 1f ? MathF.Atan2( from.y, from.x ) : Runner.IsValid() ? Runner.Angle : 0f;
		if ( Runner.IsValid() )
		{
			var minAng = LostRoundMinArc / MathF.Max( 1f, track );
			var delta = ang - Runner.Angle;
			while ( delta < 0f )
				delta += MathF.Tau;
			while ( delta >= MathF.Tau )
				delta -= MathF.Tau;
			if ( delta < minAng )
				ang = Runner.Angle + minAng;
		}

		return ArenaGeometry.FromAngle( ang ) * track;
	}

	protected override void OnStart()
	{
		runStartedAt = Time.Now;
		UserSettings.Load();
		Mouse.Visibility = MouseVisibility.Visible;
		Mouse.CursorType = "crosshair";
		ArenaMusic.Tick( this );
	}

	protected override void OnDestroy()
	{
		ArenaMusic.Stop();
	}

	public void Retire( Enemy enemy )
	{
		if ( !enemy.IsValid() )
			return;

		for ( var i = 0; i < retired.Count; i++ )
		{
			if ( retired[i] == enemy )
				return;
		}

		retired.Add( enemy );
	}

	public void BeginEnemyScan()
	{
		if ( enemyScan == 0 )
			FlushRetired();

		enemyScan++;
	}

	public void EndEnemyScan()
	{
		if ( enemyScan > 0 )
			enemyScan--;

		if ( enemyScan == 0 )
			FlushRetired();
	}

	public void FlushRetired()
	{
		for ( var i = 0; i < retired.Count; i++ )
		{
			var enemy = retired[i];
			var index = Enemies.IndexOf( enemy );
			if ( index >= 0 )
			{
				var last = Enemies.Count - 1;
				Enemies[index] = Enemies[last];
				Enemies.RemoveAt( last );
			}

			if ( enemy.IsValid() )
				enemy.GameObject.Destroy();
		}

		retired.Clear();
	}

	protected override void OnUpdate()
	{
		if ( enemyScan == 0 )
			FlushRetired();

		ArenaMusic.Tick( this );

		if ( !Arena.IsValid() || !Runner.IsValid() || !Inventory.IsValid() )
			return;

		if ( Paused )
		{
			TickPause();
			return;
		}

		if ( Talking )
		{
			TickTalk();
			return;
		}

		if ( Phase == RunPhase.Menu )
		{
			TickMenu();
			return;
		}

		if ( PressedEscape() )
		{
			if ( Phase == RunPhase.Playing || Phase == RunPhase.City || Phase == RunPhase.DecideLap || Phase == RunPhase.DecideRing || Phase == RunPhase.PickTrait )
				Pause();
			else
				ShowMenu();
			return;
		}

		if ( Input.Pressed( "Reload" ) )
		{
			if ( Phase == RunPhase.Won || Phase == RunPhase.Extracted )
				return;

			if ( Phase == RunPhase.City || Phase == RunPhase.Playing || Phase == RunPhase.DecideLap || Phase == RunPhase.DecideRing || Phase == RunPhase.PickTrait )
				Restart();
			else
				EnterCity( false );
			return;
		}

		if ( bossWon )
		{
			FinishBossWin();
			return;
		}

		if ( Phase == RunPhase.City )
		{
			if ( Input.Pressed( "Jump" ) )
			{
				Restart();
				return;
			}

			City?.Tick();
			return;
		}

		if ( Phase == RunPhase.DecideLap )
		{
			Mouse.CursorType = "pointer";
			if ( Input.Pressed( "Slot1" ) )
			{
				Extract();
				return;
			}

			if ( Input.Pressed( "Slot2" ) )
			{
				if ( HasBossOffer )
					ContinueBoss();
				else
					ContinueRun();
				return;
			}

			return;
		}

		if ( Phase == RunPhase.DecideRing )
		{
			Mouse.CursorType = "pointer";
			if ( Input.Pressed( "Slot1" ) )
			{
				Extract();
				return;
			}

			if ( HasNextRing && Input.Pressed( "Slot2" ) )
				EnterNextRing();
			return;
		}

		if ( Phase == RunPhase.PickTrait )
		{
			Mouse.CursorType = "pointer";
			var slotCount = Math.Min( offers.Count, OfferSlots.Length );
			for ( var i = 0; i < slotCount; i++ )
			{
				if ( Input.Pressed( OfferSlots[i] ) )
				{
					TryBuyOfferAt( i );
					return;
				}
			}

			if ( !starterPick && Input.Pressed( "Use" ) )
			{
				TryBuyAll();
				return;
			}

			if ( Input.Pressed( "Jump" ) )
				LeaveShop();
			return;
		}

		if ( Phase == RunPhase.Extracted )
		{
			Mouse.CursorType = "pointer";
			if ( Input.Pressed( "Jump" ) )
				ChooseCity();
			return;
		}

		if ( Phase == RunPhase.Won )
		{
			Mouse.CursorType = "pointer";
			if ( Input.Pressed( "Slot1" ) )
			{
				ChooseAscend();
				return;
			}

			if ( Input.Pressed( "Slot2" ) )
				ChooseKeep();
			return;
		}

		if ( Phase == RunPhase.Dead )
		{
			Mouse.CursorType = "pointer";
			return;
		}

		HandleFire();
		Inventory?.TryPickup();
		Inventory?.Skills.Tick( this );

		if ( Input.Pressed( "Jump" ) && Runner.TryDash() )
		{
			ArenaSounds.Jump( Runner.WorldPosition );
			dashCoachUntil = 0f;
		}

		CheckHits();
		CheckLap();
	}

	void HandleFire()
	{
		Inventory?.TickGun();
	}

	void CheckHits()
	{
		if ( Time.Now < invulnUntil || Runner.Dashing )
			return;

		var reach = Runner.PlayerRadius;

		foreach ( var enemy in Enemies )
		{
			if ( !enemy.IsValid() || !enemy.Alive )
				continue;

			if ( (enemy.Flat - Runner.Flat).Length <= enemy.Radius + reach )
			{
				Hurt( enemy.Flat, Runner.Flat - enemy.Flat );
				return;
			}
		}

		for ( var i = Shots.Count - 1; i >= 0; i-- )
		{
			var shot = Shots[i];
			if ( !shot.IsValid() || shot.Dodged )
				continue;

			if ( (shot.Flat - Runner.Flat).Length <= shot.Radius + reach )
			{
				if ( Hurt( shot.Flat, shot.Direction ) )
					shot.GameObject.Destroy();
				else
					shot.Slip();
				return;
			}
		}
	}

	bool Hurt( Vector2 from, Vector2 heading )
	{
		if ( Phase != RunPhase.Playing || TryDodge( from, heading ) )
			return false;

		if ( BarrierUp )
		{
			barrierUntil = 0f;
			invulnUntil = Time.Now + GameSettings.Run.IFrames;

			DodgeBlocked = true;
			lastDodgeAt = Time.Now;
			DodgeFlash.Spawn( Scene, Runner.GameObject, Geometry.ToPlayWorld( Runner.Flat ), from - Runner.Flat, Runner.PlayerRadius );
			ArenaSounds.Dodge( Runner.WorldPosition );
			return true;
		}

		PainYaw = YawToward( from );
		Health--;
		lastHurtAt = Time.Now;
		invulnUntil = Time.Now + GameSettings.Run.IFrames;

		var world = Geometry.ToPlayWorld( Runner.Flat );
		ImpactFlash.Spawn( Scene, world, new Color( 1f, 0.12f, 0.08f ), 3.4f );
		ImpactFlash.Spawn( Scene, world + Vector3.Up * 40f, Color.White, 1.8f );

		if ( Health > 0 )
		{
			ArenaSounds.Pain( Runner.WorldPosition );
			NoteDashCoach();
			return true;
		}

		ArenaSounds.Death( Runner.WorldPosition );
		VacuumBones();
		Inventory?.ChamberAll();
		InBossFight = false;
		Phase = RunPhase.Dead;
		var total = ScaleReward( Math.Max( 0, Stash ) );
		ReturnedBiomass = total / 3;
		BurnedRounds = total - ReturnedBiomass;
		feedClosedOnDeath = false;
		if ( ReturnedBiomass > 0 && City.IsValid() )
		{
			var before = FedBiomass;
			City.Deposit( ReturnedBiomass );
			FedBiomass += ReturnedBiomass;
			feedClosedOnDeath = before < WinNeed && FedBiomass >= WinNeed;
		}

		Say( "dead" );
		Autosave();
		return true;
	}


	void NoteDashCoach()
	{
		if ( !talk.Remember( "dash" ) )
			return;

		dashCoachUntil = Time.Now + 8f;
		Autosave();
	}

	bool TryDodge( Vector2 from, Vector2 heading )
	{
		var chance = DodgeChance;
		if ( chance <= 0f || (chance < 1f && Game.Random.Float( 0f, 1f ) >= chance) )
			return false;

		Dodges++;
		DodgeBlocked = false;
		DodgeYaw = YawToward( from );
		lastDodgeAt = Time.Now;
		invulnUntil = Time.Now + GameSettings.Run.IFrames;

		Runner.Juke( DodgeSide( from, heading ) );
		DodgeFlash.Spawn( Scene, Runner.GameObject, Geometry.ToPlayWorld( Runner.Flat ), from - Runner.Flat, Runner.PlayerRadius );
		ArenaSounds.Dodge( Runner.WorldPosition );
		return true;
	}

	Vector2 DodgeSide( Vector2 from, Vector2 heading )
	{
		var offset = Runner.Flat - from;
		if ( heading.Length < 0.01f )
			heading = offset;
		if ( heading.Length < 0.01f )
			heading = Runner.Tangent;

		var side = new Vector2( -heading.y, heading.x ).Normal;
		var lean = side.x * offset.x + side.y * offset.y;
		if ( MathF.Abs( lean ) < 1f )
			return Game.Random.Float( 0f, 1f ) < 0.5f ? -side : side;

		return lean < 0f ? -side : side;
	}

	public void TryHurt()
	{
		TryHurt( Runner.IsValid() ? Runner.Flat : Vector2.Zero );
	}

	public void TryHurt( Vector2 from )
	{
		if ( Time.Now < invulnUntil || (Runner.IsValid() && Runner.Dashing) )
			return;

		Hurt( from, Runner.IsValid() ? Runner.Flat - from : Vector2.Zero );
	}

	float YawToward( Vector2 from )
	{
		if ( !Runner.IsValid() )
			return 0f;

		var forward = Aim.IsValid() ? Aim.Direction : Runner.Tangent;
		if ( forward.Length < 0.01f )
			forward = Runner.Tangent;

		var hit = from - Runner.Flat;
		if ( hit.Length < 0.01f || forward.Length < 0.01f )
			return 0f;

		var face = forward.Normal;
		var to = hit.Normal;
		var yaw = MathX.RadianToDegree( MathF.Atan2( face.x * to.y - face.y * to.x, face.x * to.x + face.y * to.y ) );
		return Math.Clamp( yaw, -70f, 70f );
	}

	public void NoteArmor()
	{
		if ( Time.Now < armorNoticeAt )
			return;

		armorNoticeAt = Time.Now + 0.85f;
		var text = T.PlaceArmor( Location );
		if ( !string.IsNullOrEmpty( text ) )
			Announce( text );
	}

	public void BeatBoss()
	{
		if ( bossWon )
			return;

		bossWon = true;
		InBossFight = false;
		ArenaSounds.Pickup();
	}

	void FinishBossWin()
	{
		VacuumBones();
		bossWon = false;

		if ( Arena.IsValid() )
		{
			Geometry.CoreSolid = true;
			Geometry.ClearBossWalls();
		}

		Inventory?.ChamberAll( keepCooldowns: true );

		if ( LocationIndex > BestLine )
			BestLine = LocationIndex;

		NoteProgress( ProgressGoal.BeatBoss, Location );

		Phase = RunPhase.DecideRing;
		ArenaSounds.Tele();

		if ( HasNextRing )
		{
			Announce( T.F( T.Announce.RingClearNext, NextRingCode, NextRingRule ) );
			Say( "ring" );
		}

		Autosave();
	}

	void CheckLap()
	{
		if ( Phase != RunPhase.Playing || InBossFight )
			return;

		if ( CanSkipLap && !skipHinted )
		{
			skipHinted = true;
			Announce( T.Announce.ArenaSkip );
			Say( "skip" );
		}

		if ( Runner.IsValid() && Runner.Lap > Lap )
		{
			OpenLapClear();
			return;
		}

		if ( !CanSkipLap || !Input.Pressed( "Use" ) )
			return;

		Runner.FinishCurrentLap();
		OpenLapClear();
	}

	void OpenLapClear()
	{
		if ( Phase != RunPhase.Playing )
			return;

		VacuumBones();
		Inventory?.ChamberAll( keepCooldowns: true );
		skipHinted = false;
		Phase = RunPhase.DecideLap;
		ArenaSounds.Tele();
		NoteProgress( ProgressGoal.FinishLap );
		if ( !HasBossOffer )
			Say( "lap" );
	}

	public void ChooseExtract()
	{
		if ( Halted || (Phase != RunPhase.DecideLap && Phase != RunPhase.DecideRing) )
			return;

		Extract();
	}

	public void ChooseNextRing()
	{
		if ( Halted || Phase != RunPhase.DecideRing || !HasNextRing )
			return;

		EnterNextRing();
	}

	public void ChooseContinue()
	{
		if ( Halted || Phase != RunPhase.DecideLap || HasBossOffer )
			return;

		ContinueRun();
	}

	public void ChooseBoss()
	{
		if ( Halted || Phase != RunPhase.DecideLap || !HasBossOffer )
			return;

		ContinueBoss();
	}

	public void ChooseUpgrade( TrinketDef trait )
	{
		if ( Halted || Phase != RunPhase.PickTrait )
			return;

		TryBuyOffer( trait );
	}

	public void ChooseUpgradeAt( int index )
	{
		if ( Halted || Phase != RunPhase.PickTrait )
			return;

		TryBuyOfferAt( index );
	}

	public void ChooseBuyAll()
	{
		if ( Halted || Phase != RunPhase.PickTrait )
			return;

		TryBuyAll();
	}

	public void ChooseShopGo()
	{
		if ( Halted || Phase != RunPhase.PickTrait )
			return;

		LeaveShop();
	}

	public void ChooseRefreshShop()
	{
		if ( Halted || Phase != RunPhase.PickTrait || starterPick )
			return;

		if ( ShopRefreshFree )
			freeRefreshSpent = true;
		else
		{
			var price = ShopRefreshCost;
			if ( Scrap < price )
			{
				ArenaSounds.Deny();
				Announce( T.F( T.Announce.NeedScrap, price - Scrap ) );
				return;
			}

			Scrap -= price;
			shopRefreshUses++;
		}

		RollShop();
		ArenaSounds.Pickup();
	}

	public void ChooseToggleHold( int index )
	{
		if ( Halted || Phase != RunPhase.PickTrait || starterPick )
			return;

		if ( index < 0 || index >= offers.Count )
			return;

		var offer = offers[index];
		if ( offer.Bought || offer.Trait is null || TraitLocked( offer.Trait ) )
		{
			ArenaSounds.Deny();
			return;
		}

		if ( offer.Held )
		{
			offer.Held = false;
			ArenaSounds.MenuOk();
			return;
		}

		var price = ShopLockCost;
		if ( price > 0 )
		{
			if ( Scrap < price )
			{
				ArenaSounds.Deny();
				Announce( T.F( T.Announce.NeedScrap, price - Scrap ) );
				return;
			}

			Scrap -= price;
		}

		offer.Held = true;
		ArenaSounds.MenuOk();
	}

	bool OwnsReroll()
		=> Inventory.IsValid() && Inventory.Loadout.TraitLevel( Trinkets.Find( "REROLL" ) ) > 0;

	void ResetShopRefresh()
	{
		shopRefreshUses = 0;
		freeRefreshSpent = false;
	}

	public int PriceOf( TrinketDef trait )
	{
		if ( StarterPick )
			return 0;

		if ( !Inventory.IsValid() )
			return Progression.TraitPrice( trait, 0 );

		return Progression.TraitPrice( trait, Inventory.Loadout.TraitLevel( trait ) );
	}

	public bool TraitLocked( TrinketDef trait )
		=> Inventory.IsValid() && Trinkets.Blocked( trait, Inventory.Loadout );

	public void ChooseCity()
	{
		if ( Halted || (Phase != RunPhase.Dead && Phase != RunPhase.Extracted) )
			return;

		EnterCity( false );
	}

	public void ChooseAscend()
	{
		if ( Halted || Phase != RunPhase.Won )
			return;

		Ascend++;
		FedBiomass = 0;
		feedClosedOnDeath = false;
		City?.Wipe();
		Restart();
		Announce( T.F( T.Announce.Ascended, Ascend, WinNeed ) );
	}

	public void ChooseKeep()
	{
		if ( Halted || Phase != RunPhase.Won )
			return;

		Phase = RunPhase.City;
		Mouse.CursorType = "crosshair";
		ArenaSounds.MenuOk();
		Announce( T.Announce.City );
		Say( "altar", WinNeed );
	}

	void WipeCampaign()
	{
		BestExtract = 0;
		BestLine = -1;
		Runs = 0;
		Ascend = 0;
		SacrificeUnlocked = false;
		SacrificeIntroShown = false;
		FedBiomass = 0;
		ExtractedRounds = 0;
		ExtractedBiomass = 0;
		feedClosedOnDeath = false;
		progress.Clear();
		talk.Clear();
		talkStartedAt = 0f;
		City?.Wipe();
	}

	(int Rounds, int Biomass) QuoteExtract()
	{
		var rounds = Math.Max( 0, Stash );
		if ( Phase == RunPhase.DecideRing )
			return (rounds, Math.Max( 0, GameSettings.Run.BossExtractBiomass ));

		return (rounds, ScaleReward( rounds ));
	}

	void Extract()
	{
		var quote = QuoteExtract();
		var boss = Phase == RunPhase.DecideRing;
		ExtractedRounds = quote.Rounds;
		if ( ExtractedRounds > BestExtract )
			BestExtract = ExtractedRounds;

		if ( boss )
			EnterCity( true, biomass: quote.Biomass );
		else
			EnterCity( true, quote.Rounds );
	}

	void EnterCity( bool deposit, int rounds = -1, int biomass = -1 )
	{
		if ( !deposit && Phase == RunPhase.Extracted )
		{
			Phase = RunPhase.City;
			Mouse.CursorType = "crosshair";
			Say( "altar", WinNeed );
			TrySacrificeIntro();
			return;
		}

		var packed = biomass >= 0
			? biomass
			: ScaleReward( Math.Max( 0, rounds >= 0 ? rounds : Stash ) );
		if ( deposit )
			ExtractedBiomass = packed;

		var crossed = false;
		if ( deposit && City.IsValid() )
		{
			City.Deposit( packed );
			FedBiomass += packed;
			crossed = FedBiomass >= WinNeed;
			NoteProgress( ProgressGoal.Extract );
		}
		else if ( !deposit && feedClosedOnDeath )
		{
			feedClosedOnDeath = false;
			crossed = FedBiomass >= WinNeed;
		}

		if ( Inventory.IsValid() )
			Inventory.ChamberAll();

		ClearCombat();
		City?.EnsureBuilt();
		City?.SetVisible( true );

		if ( Runner.IsValid() )
			Runner.GameObject.Enabled = false;
		ArenaSounds.Tele();
		if ( crossed )
		{
			Phase = RunPhase.Won;
			Mouse.CursorType = "pointer";
			Announce( T.Announce.Won );
			Say( "won" );
			Autosave();
			return;
		}

		if ( deposit )
		{
			Phase = RunPhase.Extracted;
			Mouse.CursorType = "pointer";
		}
		else
		{
			Phase = RunPhase.City;
			Mouse.CursorType = "crosshair";
			Say( "altar", WinNeed );
		}

		if ( !deposit )
			Announce( T.Announce.City );
		Autosave();
	}

	void ContinueRun()
	{
		pendingBoss = false;
		Lap = Runner.Lap;
		NoteSacrificeUnlock();
		Runner.ApplyPace( Lap );
		GrantContinueRounds();
		BeginTraitPick();
		ArenaSounds.Pickup();
	}

	void ContinueBoss()
	{
		pendingBoss = true;
		Lap = Runner.Lap;
		NoteSacrificeUnlock();
		Runner.ApplyPace( Lap );
		var added = GrantContinueRounds();
		BeginTraitPick();
		ArenaSounds.Warn();
		Announce( T.F( T.Announce.BossContinue, Locations.FightCall( Location ), added, Stash ) );
	}

	int GrantContinueRounds()
	{
		var want = Progression.RoundsGranted( Lap );
		Inventory?.GrowMag( want );
		Stash += want;
		return want;
	}

	void BeginTraitPick( bool opening = false )
	{
		starterPick = opening;
		ResetShopRefresh();
		RollShop();
		Phase = RunPhase.PickTrait;
	}

	void RollShop()
	{
		var loadout = Inventory.Loadout;
		var available = new List<TrinketDef>();
		foreach ( var trait in Trinkets.All )
		{
			if ( Trinkets.Blocked( trait, loadout ) )
				continue;

			if ( loadout.TraitLevel( trait ) <= 0 && Trinkets.TooEarly( trait, Lap ) )
				continue;

			if ( loadout.TraitLevel( trait ) >= trait.Cap )
				continue;

			if ( !Trinkets.OfferOpen( trait, loadout, Lap ) )
				continue;

			available.Add( trait );
		}

		var count = City.IsValid() ? City.Stats().OfferCount : GameSettings.City.MinOffers;
		count = Math.Clamp( count, GameSettings.City.MinOffers, GameSettings.City.MaxOffers );

		var taken = new List<TrinketDef>();
		var slots = new List<ShopOffer>();
		var held = 0;
		if ( !starterPick )
		{
			foreach ( var old in offers )
			{
				var keep = old.Held && !old.Bought && old.Trait is not null
					&& !Trinkets.Blocked( old.Trait, loadout )
					&& loadout.TraitLevel( old.Trait ) < old.Trait.Cap
					&& Trinkets.OfferOpen( old.Trait, loadout, Lap );

				slots.Add( keep ? old : null );
				if ( !keep )
					continue;

				held++;
				taken.Add( old.Trait );
				available.Remove( old.Trait );
			}
		}

		offers.Clear();
		while ( slots.Count > 0 && slots[slots.Count - 1] is null )
			slots.RemoveAt( slots.Count - 1 );

		var fresh = Math.Max( 0, count - held );
		for ( var i = 0; i < slots.Count && fresh > 0; i++ )
		{
			if ( slots[i] is not null )
				continue;

			if ( !TryTakeTrait( available, loadout, Scrap, taken, out var trait ) )
				break;

			taken.Add( trait );
			slots[i] = new ShopOffer { Trait = trait, LeftPlate = Game.Random.Int( 0, 1 ) == 0 };
			fresh--;
		}

		slots.RemoveAll( slot => slot is null );
		while ( fresh > 0 )
		{
			if ( !TryTakeTrait( available, loadout, Scrap, taken, out var trait ) )
				break;

			taken.Add( trait );
			slots.Add( new ShopOffer { Trait = trait, LeftPlate = Game.Random.Int( 0, 1 ) == 0 } );
			fresh--;
		}

		offers.AddRange( slots );
	}

	bool TryTakeTrait( List<TrinketDef> available, RunLoadout loadout, int budget, List<TrinketDef> taken, out TrinketDef pick )
	{
		bool Used( TrinketDef trait )
		{
			foreach ( var skip in taken )
			{
				if ( skip == trait )
					return true;
			}

			return false;
		}

		var pool = new List<TrinketDef>();
		foreach ( var trait in available )
		{
			if ( !Used( trait ) )
				pool.Add( trait );
		}

		if ( pool.Count == 0 )
		{
			pick = null;
			return false;
		}

		if ( budget > 0 )
		{
			var cheap = new List<TrinketDef>();
			foreach ( var trait in pool )
			{
				var level = loadout is null ? 0 : loadout.TraitLevel( trait );
				if ( Progression.TraitPrice( trait, level ) <= budget )
					cheap.Add( trait );
			}

			if ( cheap.Count > 0 )
				pool = cheap;
		}

		pick = WeightedTrait( pool, loadout );
		available.Remove( pick );
		return true;
	}

	static TrinketDef WeightedTrait( List<TrinketDef> pool, RunLoadout loadout )
	{
		var total = 0;
		foreach ( var trait in pool )
			total += DrawWeight( trait, loadout );

		if ( total <= 0 )
			return pool[0];

		var roll = Game.Random.Int( 0, total - 1 );
		var acc = 0;
		foreach ( var trait in pool )
		{
			acc += DrawWeight( trait, loadout );
			if ( roll < acc )
				return trait;
		}

		return pool[0];
	}

	static int DrawWeight( TrinketDef trait, RunLoadout loadout ) => Trinkets.Weight( trait, loadout );

	void TryBuyOffer( TrinketDef trait )
	{
		for ( var i = 0; i < offers.Count; i++ )
		{
			if ( !offers[i].Bought && offers[i].Trait == trait )
			{
				TryBuyOfferAt( i );
				return;
			}
		}

		ArenaSounds.Deny();
	}

	void TryBuyOfferAt( int index )
	{
		if ( index < 0 || index >= offers.Count || offers[index].Bought )
		{
			ArenaSounds.Deny();
			return;
		}

		var trait = offers[index].Trait;
		if ( TraitLocked( trait ) )
		{
			ArenaSounds.Deny();
			return;
		}

		var price = PriceOf( trait );
		if ( Scrap < price )
		{
			ArenaSounds.Deny();
			Announce( T.F( T.Announce.NeedScrap, price - Scrap ) );
			return;
		}

		var owned = Inventory.Loadout.TraitLevel( trait );
		Scrap -= price;
		Inventory.Loadout.Install( trait );
		offers[index].Bought = true;
		DropBlockedOffers();
		var added = owned <= 0 ? Trinkets.Unlocks( trait ) : "";
		if ( added.Length > 0 )
			Announce( T.F( T.Announce.ShopAdded, added ) );
		ArenaSounds.Pickup();
		if ( !starterPick )
			NoteProgress( ProgressGoal.BuyTrait );

		if ( starterPick )
			LeaveShop();
	}

	void TryBuyAll()
	{
		if ( !ShopCanBuyAll )
		{
			ArenaSounds.Deny();
			if ( OpenOfferCount() >= 2 )
				Announce( T.F( T.Announce.NeedScrap, ShopBuyAllCost - Scrap ) );
			return;
		}

		for ( var i = 0; i < offers.Count; i++ )
		{
			if ( Phase != RunPhase.PickTrait )
				return;

			if ( offers[i].Bought || TraitLocked( offers[i].Trait ) )
				continue;

			TryBuyOfferAt( i );
		}
	}

	void LeaveShop()
	{
		if ( Phase != RunPhase.PickTrait )
			return;

		var opening = starterPick;
		starterPick = false;
		ResetShopRefresh();

		var fight = pendingBoss;
		pendingBoss = false;

		if ( fight )
			SpawnBoss();
		else
			SpawnWave( Lap );

		Phase = RunPhase.Playing;

		if ( opening || fight )
			ArenaSounds.Fight();
		else
			ArenaSounds.Change();

		if ( opening )
			Say( "intro" );

		if ( fight )
		{
			var hint = Locations.FightHint( Location );
			if ( !string.IsNullOrEmpty( hint ) )
				Announce( hint );
		}
	}

	void DropBlockedOffers()
	{
		for ( var i = offers.Count - 1; i >= 0; i-- )
		{
			if ( offers[i].Bought )
				continue;

			if ( TraitLocked( offers[i].Trait ) )
				offers.RemoveAt( i );
		}
	}

	int OpenOfferCount()
	{
		var n = 0;
		foreach ( var offer in offers )
		{
			if ( !offer.Bought && !TraitLocked( offer.Trait ) )
				n++;
		}

		return n;
	}

	int RemainingOfferCost()
	{
		var scratch = Inventory.IsValid() ? Inventory.Loadout.Clone() : new RunLoadout();
		var sum = 0;
		foreach ( var offer in offers )
		{
			if ( offer.Bought || offer.Trait is null || Trinkets.Blocked( offer.Trait, scratch ) )
				continue;

			sum += Progression.TraitPrice( offer.Trait, scratch.TraitLevel( offer.Trait ) );
			scratch.Install( offer.Trait );
		}

		return sum;
	}

	public void TestBoss()
	{
		if ( Talking )
			SkipTalk();

		City?.ClearShots();
		ClearCombat();

		if ( Runner.IsValid() )
		{
			Runner.GameObject.Enabled = true;
			Runner.ResetToStart( Arena.IsValid() ? Arena.StartAngle : MathF.PI * 0.5f );
			Runner.ApplyPace( 1 );
		}

		Phase = RunPhase.Playing;
		Health = HeartMax;
		if ( City.IsValid() )
		{
			var stats = City.Stats();
			if ( Runner.IsValid() )
			{
				Runner.ApplyCity( stats );
				Runner.ApplyPace( 1 );
			}

			if ( Inventory.IsValid() )
			{
				Inventory.ResetLoadout();
				Inventory.Loadout.BonusDamage = stats.BonusDamage;
				var rounds = Math.Max( 1, GameSettings.Run.BossOfferLap );
				Inventory.GrowMag( rounds - 1 );
			}

			City.SetVisible( false );
		}

		Lap = 1;
		Location = RunLocation.Glass;
		if ( Arena.IsValid() )
			Arena.ApplyLocation( Location );
		if ( layoutSeed == 0 )
			layoutSeed = Game.Random.Int( 1, int.MaxValue - 1 );
		pendingBoss = false;
		bossWon = false;
		ClearPause();
		runStartedAt = Time.Now;
		Mouse.CursorType = "crosshair";
		SpawnBoss( false );
		ArenaSounds.Fight();
	}

	public void TestWave( int lap )
	{
		lap = Math.Max( 1, lap );
		var running = Phase is RunPhase.Playing or RunPhase.DecideLap or RunPhase.DecideRing or RunPhase.PickTrait;
		if ( !running )
			Restart();

		if ( Talking )
			SkipTalk();

		ClearCombat();
		for ( var next = Lap + 1; next <= lap; next++ )
		{
			Lap = next;
			GrantContinueRounds();
		}

		Lap = lap;
		NoteSacrificeUnlock();
		Inventory?.ChamberAll();
		pendingBoss = false;
		bossWon = false;
		skipHinted = false;
		ClearPause();

		if ( Runner.IsValid() )
		{
			Runner.GameObject.Enabled = true;
			Runner.JumpToLap( lap, Arena.IsValid() ? Arena.StartAngle : MathF.PI * 0.5f );
			Runner.ApplyPace( lap );
		}

		starterPick = false;
		SpawnWave( lap );
		Phase = RunPhase.Playing;
		Mouse.CursorType = "crosshair";
		ArenaSounds.Fight();
	}

	void SpawnBoss( bool announce = true )
	{
		ClearEnemies();
		Geometry.CoreSolid = false;
		Geometry.ClearBossWalls();
		InBossFight = true;
		RollArena( Lap );

		if ( Location == RunLocation.Glass )
		{
			var lensObject = Scene.CreateObject();
			lensObject.Name = "Lens";

			var lensEnemy = lensObject.AddComponent<Enemy>();
			lensEnemy.Arena = Arena;
			lensEnemy.Loop = this;
			lensEnemy.Setup( EnemyKind.Lens, Vector2.Zero, ScaleHealth( Progression.BossHealth( Lap, LocationIndex ) ) );
			Enemies.Add( lensEnemy );

			var lens = lensObject.AddComponent<ArenaLens>();
			lens.Arm( lensEnemy );
			if ( announce )
				Say( "lens" );
			return;
		}

		var go = Scene.CreateObject();
		go.Name = "Core";

		var enemy = go.AddComponent<Enemy>();
		enemy.Arena = Arena;
		enemy.Loop = this;
		enemy.Setup( EnemyKind.Core, Vector2.Zero, ScaleHealth( Progression.BossHealth( Lap, LocationIndex ) ) );
		Enemies.Add( enemy );

		var boss = go.AddComponent<ArenaBoss>();
		boss.Arm( enemy );
		if ( announce )
			Say( "core" );
	}

	void SpawnWave( int lap )
	{
		ClearEnemies();
		if ( Arena.IsValid() )
		{
			Geometry.CoreSolid = true;
			Geometry.ClearBossWalls();
		}

		RollArena( lap );

		var wave = GameSettings.Enemies.Wave;
		var inner = Geometry.CoreRadius + wave.InnerPad;
		var hunt = MathX.Lerp( inner, Geometry.TrackInner - wave.HuntOuterPad, wave.HuntMix );
		var mid = MathX.Lerp( inner, Geometry.TrackInner - wave.MidOuterPad, wave.MidMix );
		var outer = Geometry.TrackInner - wave.OuterPad;
		var offset = Runner.Angle + MathF.PI;

		void Add( EnemyKind kind, float angle, float radius, int hp )
		{
			var copies = Progression.WaveCopies;
			for ( var n = 0; n < copies; n++ )
			{
				var go = Scene.CreateObject();
				go.Name = kind.ToString();

				var enemy = go.AddComponent<Enemy>();
				enemy.Arena = Arena;
				enemy.Loop = this;
				enemy.Setup( kind, ArenaGeometry.FromAngle( LowerHalf( angle + n * wave.ExtraAngle - offset, wave.EdgeAngle ) ) * radius, hp );
				Enemies.Add( enemy );
			}
		}

		if ( Location == RunLocation.Glass )
		{
			SpawnGlassWave( lap, offset, hunt, mid, inner, Add );
			return;
		}

		var hp = BodyHealth( lap );
		var count = RosterCount( lap );
		Add( EnemyKind.Chaser, offset, hunt, hp );
		if ( lap <= 1 )
		{
			// First lap: just more plain chasers (6 total, 2 bones each = 12).
			Add( EnemyKind.Chaser, offset + 2.1f, mid, hp );
			Add( EnemyKind.Chaser, offset + 4.2f, hunt, hp );
		}

		if ( count >= 2 )
			Add( WaveCloak( EnemyKind.Chaser ), offset + 3.1f, hunt, hp );
		if ( count >= 3 )
			Add( EnemyKind.Shield, offset + 1.5f, mid, hp );
		if ( count >= 4 )
			Add( EnemyKind.Shooter, offset + 2.5f, mid, hp );
		if ( count >= 5 )
			Add( EnemyKind.Shield, offset + 3.6f, mid, hp );
		if ( count >= 6 )
			Add( EnemyKind.Shooter, offset + 5.0f, outer - 40f, hp );

		AddWaveExtras( lap, offset, hunt, mid, inner, Add, EnemyKind.Chaser );
	}

	static float LowerHalf( float relative, float edge )
	{
		var wrapped = relative - MathF.Tau * MathF.Floor( (relative + MathF.PI) / MathF.Tau );
		var reach = MathF.PI * 0.5f - Math.Clamp( edge, 0f, MathF.PI * 0.5f );
		return -MathF.PI * 0.5f + wrapped / MathF.PI * reach;
	}

	void SpawnGlassWave( int lap, float offset, float hunt, float mid, float inner, Action<EnemyKind, float, float, int> add )
	{
		var hp = BodyHealth( lap );
		var count = RosterCount( lap );
		add( EnemyKind.Splinter, offset, hunt, hp );
		if ( lap <= 1 )
			add( EnemyKind.Splinter, offset + 3.1f, mid, hp );

		if ( count >= 2 )
			add( WaveCloak( EnemyKind.Splinter ), offset + 1.4f, mid, hp );
		if ( count >= 3 )
			add( EnemyKind.Shardguard, offset + 3.8f, mid, hp );
		if ( count >= 4 )
			add( EnemyKind.Shooter, offset + 2.4f, mid, hp );
		if ( count >= 5 )
			add( EnemyKind.Splinter, offset + 3.0f, hunt, hp );
		if ( count >= 6 )
			add( EnemyKind.Chaser, offset + 3.6f, inner, hp );

		AddWaveExtras( lap, offset, hunt, mid, inner, add, EnemyKind.Splinter );
	}

	void AddWaveExtras( int lap, float offset, float hunt, float mid, float inner, Action<EnemyKind, float, float, int> add, EnemyKind kind )
	{
		var extra = Progression.ExtraBodies( lap, LocationIndex );
		for ( var i = 0; i < extra; i++ )
		{
			var angle = offset + MathF.Tau * ( i + 0.37f ) / extra;
			var ring = ( i % 3 ) switch
			{
				0 => hunt,
				1 => mid,
				_ => inner
			};
			add( WaveCloak( kind ), angle, ring, ExtraHealth( lap ) );
		}
	}

	int BodyHealth( int lap ) => ScaleHealth( Progression.WaveHealth( WaveBodyHp( lap ), lap, LocationIndex ) );

	int ExtraHealth( int lap ) => ScaleHealth( Progression.WaveHealth( WaveExtraHp( lap ), lap, LocationIndex ) );

	static int RosterCount( int lap )
	{
		if ( lap <= 1 )
			return 1;

		var span = Math.Max( 1, GameSettings.Run.BossOfferLap - 1 );
		var climb = Math.Clamp( (lap - 1f) / span, 0f, 1f );
		return Math.Clamp( 2 + (int)MathF.Round( climb * 4f ), 2, 6 );
	}

	static int WaveBodyHp( int lap )
	{
		var boss = Math.Max( 2, GameSettings.Run.BossOfferLap );
		var climb = Math.Clamp( (Math.Max( 1, lap ) - 1f) / (boss - 1), 0f, 1f );
		var hp = (int)MathF.Round( 1f + climb * 9f );
		if ( lap > boss )
			hp += lap - boss;

		return Math.Max( 1, hp );
	}

	static int WaveExtraHp( int lap )
	{
		if ( lap <= 1 )
			return 1;

		var boss = Math.Max( 2, GameSettings.Run.BossOfferLap );
		var climb = Math.Clamp( (lap - 1f) / (boss - 1), 0f, 1f );
		var hp = (int)MathF.Round( 2f + climb * 3f );
		if ( lap > boss )
			hp += (lap - boss) / 2;

		return Math.Max( 1, hp );
	}

	EnemyKind WaveCloak( EnemyKind fallback ) => Locations.IsLast( Location ) ? EnemyKind.Glimmer : fallback;

	void EnterNextRing()
	{
		if ( !HasNextRing )
			return;

		Inventory?.ChamberAll( keepCooldowns: true );
		NoteProgress( ProgressGoal.RideNextRing );
		if ( Health < HeartMax )
			Health += GameSettings.Run.RingHeal;

		Location = Locations.Next( Location );
		Lap = 1;
		skipHinted = false;
		pendingBoss = false;
		InBossFight = false;

		if ( Arena.IsValid() )
			Arena.ApplyLocation( Location );

		if ( Runner.IsValid() )
		{
			Runner.GameObject.Enabled = true;
			Runner.ResetLap( Arena.IsValid() ? Arena.StartAngle : MathF.PI * 0.5f );
			Runner.ApplyPace( 1 );
		}

		ClearCombat();
		SpawnWave( 1 );
		Phase = RunPhase.Playing;
		Mouse.CursorType = "crosshair";
		ArenaSounds.Tele();
		Announce( T.F( T.Announce.PlaceRule, LocationCode, LocationRule ) );
		Say( "yard" );
		Autosave();
	}

	public void RerollBoard()
	{
		RollArena( Lap );
	}

	void RollArena( int lap )
	{
		if ( !Arena.IsValid() )
			return;

		var lensFight = InBossFight && Location == RunLocation.Glass;
		Arena.RollLayout( lap, unchecked( layoutSeed + LocationIndex * 104729 ), !lensFight );
		NudgeLiveRounds();
	}

	void NudgeLiveRounds()
	{
		if ( !Inventory.IsValid() )
			return;

		foreach ( var shot in Inventory.Live )
			shot?.NudgeOut();

		Inventory.NudgeDropped();
	}

	void ClearCombat()
	{
		InBossFight = false;
		if ( Arena.IsValid() )
		{
			Geometry.CoreSolid = true;
			Geometry.ClearBossWalls();
		}

		ClearEnemies();
		VacuumBones();
		ClearGibs();

		Inventory?.ClearShots();

		foreach ( var shot in Shots.ToArray() )
		{
			if ( shot.IsValid() )
				shot.GameObject.Destroy();
		}

		Shots.Clear();
	}

	void VacuumBones()
	{
		var gained = 0;
		foreach ( var bone in Bones.ToArray() )
		{
			if ( bone.IsValid() )
				gained += bone.Harvest();
		}

		Bones.Clear();
		if ( gained > 0 )
			Scrap += gained;
	}

	void ClearGibs()
	{
		foreach ( var gib in Gibs.ToArray() )
		{
			if ( gib.IsValid() )
				gib.GameObject.Destroy();
		}

		Gibs.Clear();
	}

	void ClearEnemies()
	{
		foreach ( var enemy in Enemies )
		{
			if ( enemy.IsValid() )
				enemy.GameObject.Destroy();
		}

		foreach ( var corpse in corpses )
		{
			if ( corpse.IsValid() )
				corpse.GameObject.Destroy();
		}

		Enemies.Clear();
		retired.Clear();
		corpses.Clear();
	}
}

public sealed class ShopOffer
{
	public TrinketDef Trait { get; set; }
	public bool Bought { get; set; }
	public bool LeftPlate { get; set; }
	public bool Held { get; set; }
}

