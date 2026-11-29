using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class GameplayManager : ScreenManager
{

    public List<NoteManager> NoteManagers;
    public NoteGenerator NoteGenerator;
    public HudManager HudManager;
    public PauseMenu PauseMenu;
    public SongStarScoreValues SongStarScoreValues = new();
    public NetworkPlayerList NetworkPlayerList;
    public GameplayStateHelper StateHelper;
    public GameplayStateValues StateValues;
    public SectionTracker SectionTracker;

    public float SongPosition
    {
        get { return _songManager.GetSongPosition(); }
    }

    public float SongPositionInBeats
    {
        get { return _songManager.GetSongPositionInBeats(); }
    }

    public bool ShowLrrDisplay
    {
        get
        {
            if (!CoreManager.Settings.LrrDisplayEnabled)
            {
                return false;
            }
            return CoreManager.IsNetGame && _playerManager.GetLocalPlayers().Count == 1
                               || !CoreManager.IsNetGame && _playerManager.GetLocalPlayers().Count <= 2;
        }
    }

    public void DisableAllTurbos()
    {
        if (_playerManager.AnyTurboActive())
        {
            PlaySfx(SoundEvent.Gameplay_TurboOff);
        }
        _playerManager.DisableAllTurbos();

        foreach (var note in NoteManagers)
        {
            note.TurboActive = false;
        }

        HudManager.UpdateEnergyMeter(_playerManager.AnyTurboActive());
    }

    public GameplayScreenState GameplayState = GameplayScreenState.NotStarted;
    public GameObject NoteHighways;

    public const double OUTRO_TIME = 2.0;

    /// <summary>
    /// Vertical spacing applied to the note highways when there are four or more players.
    /// </summary>
    public const int FOUR_PLAYER_HUD_SPACING = -10;

    private PlayerManager _playerManager;
    private AllyBoostManager _allyBoostManager;
    private SongManager _songManager;
    private SongStarValueCalculator _songStarValueCalculator;
    private LrrContainer _lrrContainer;
    private BackgroundManager _backgroundManager;

    private HitJudge _hitJudge;
    private DateTime _lastUpdate = DateTime.Now;
    private DateTime _outroTime;
    private bool _isSongLoading;
    private bool _startSignalReceived = false;

    private DateTime _songLoadStart;

    void Awake()
    {
        if (!FindCoreManager())
        {
            return;
        }

        _hitJudge = new HitJudge();
        _playerManager = CoreManager.PlayerManager;
        _songManager = FindObjectOfType<SongManager>();
        _songStarValueCalculator = FindObjectOfType<SongStarValueCalculator>();
        _lrrContainer = FindObjectOfType<LrrContainer>();
        _backgroundManager = FindObjectOfType<BackgroundManager>();
        Helpers.AutoAssign(ref _allyBoostManager);
    }

    private void SetupNoteHighways()
    {
        foreach (var noteManager in NoteManagers.Where(e => e.ParentEnabled))
        {
            var player = _playerManager.GetLocalPlayers().Single(e => e.Slot == noteManager.Slot);
            NoteGenerator.LoadOrGenerateSongNotes(_songManager.CurrentSong, player.ChartGroup, player.Difficulty, noteManager);
            NoteGenerator.GenerateBeatLines(_songManager.CurrentSong, noteManager);
            noteManager.ApplyNoteSkin(player.NoteSkin, player.LabelSkin);
            noteManager.CalculateAbsoluteTimes(_songManager.CurrentSong.Bpm);
            noteManager.ScrollSpeed = player.ScrollSpeed;
            noteManager.FixedBgScrollSpeed = player.Momentum != 0;
            _playerManager.SetMaxPerfPoints(noteManager.MaxPerfPoints, player.Slot);
            noteManager.ScrollingBackgroundOpacity = 0.0f;
            noteManager.LaneOrderType = player.LaneOrderType;
            noteManager.SetImpactZoneSprites(false);
        }
    }

    private void AssignManagers()
    {
        var num = 0;
        var multiplayer = _playerManager.Players.Count > 1;
        foreach (var noteManager in NoteManagers)
        {
            noteManager.ParentEnabled = false;
        }

        foreach (var player in _playerManager.GetLocalPlayers())
        {
            var pHudManager = HudManager.PlayerHudManagers[num];
            pHudManager.ShowRankings = multiplayer;
            pHudManager.Player = player;
            player.HudManager = HudManager.PlayerHudManagers[num];
            NoteManagers[num].Slot = player.Slot;
            NoteManagers[num].AutoPlayEnabled = player.AutoPlayEnabled;
            NoteManagers[num].ParentEnabled = true;

            num++;
        }

    }

    void Start()
    {
        Debug.Log($"GameplayManager Start\r\n--------------------");
        Debug.Log($"Selected Song: {CoreManager.CurrentSongData}");
        Debug.Log($"    ID: {CoreManager.CurrentSongData.ID}, Version: {CoreManager.CurrentSongData.Version}");
        Debug.Log($"IsNetGame: {CoreManager.IsNetGame}, IsHost: {CoreManager.IsHost}");

        CoreManager.SongPreviewManager.StopPreviews();

        SetNoteHighwayScale();

        NetworkPlayerList.gameObject.SetActive(CoreManager.IsNetGame);
        NetworkPlayerList.RefreshAll();
        HudManager.UpdateStarsWithScore = CoreManager.IsHost;

        AssignManagers();

        // Reset all players, including remote players.
        _playerManager.ResetPlayers(true);
        _allyBoostManager.Init(_playerManager);

        // Set the team score category now based on the number of players present when the song starts. Should any players join or leave mid-game, this category should not change.
        StateValues.TeamScoreCategory = _playerManager.GetScoreCategory();

        InitTurbo();

        if (!CoreManager.IsNetGame)
        {
            _startSignalReceived = true;
        }

        var selectedSongData = CoreManager.CurrentSongData;
        StartLoadingSong(selectedSongData);
        SetupNoteHighways();
        CalculateLrrData();

        // Temporary value. This will get set properly once the song goes past its playable state.
        _outroTime = DateTime.Now.AddDays(1);
        _lastUpdate = DateTime.Now;

        Debug.Log($"GameplayManager Startup Complete");
    }

    private void SetNoteHighwayScale()
    {
        var fourPlayers = _playerManager.GetLocalPlayers().Count >= 4;
        NoteHighways.GetComponent<VerticalLayoutGroup>().spacing = fourPlayers ? FOUR_PLAYER_HUD_SPACING : 0;
    }

    private void InitTurbo()
    {
        this.DisableAllTurbos();

        StateValues.Energy = 0.0f;
        StateValues.MaxEnergy = _playerManager.Players.Count(e => e.IsParticipating);

#if ENABLE_CHEATS
        StateValues.Energy = StateValues.MaxEnergy;
#endif

        HudManager.EnergyMeter.SetMaxEnergy(StateValues.MaxEnergy);
        HudManager.EnergyMeter.Energy = StateValues.Energy;
    }

    private void CalculateStarScoresFromSongData()
    {
        SongStarScoreValues = _songStarValueCalculator.CalculateSuggestedScores(CoreManager.CurrentSongData);
        HudManager.SongStarScoreValues = SongStarScoreValues;
    }

    private void CalculateLrrData()
    {
        _lrrContainer.gameObject.SetActive(ShowLrrDisplay);
        if (!ShowLrrDisplay)
        {
            return;
        }

        _lrrContainer.EnableDisplayCount(NoteManagers.Count(e => e.ParentEnabled));
        var intervalSize = _songManager.CurrentSong.BeatsPerMeasure * 2;
        int lrrIndex = 0;
        foreach (var manager in NoteManagers.Where(e => e.ParentEnabled))
        {
            var data = NoteCounter.CountNotes(manager.Notes, _songManager.GetSongEndInBeats(), _songManager.CurrentSong.Bpm, intervalSize);
            _lrrContainer.LrrDisplays[lrrIndex].SetFromData(data.LrrData, manager.Slot);
            lrrIndex++;
        }
    }

    void FixedUpdate()
    {
        var timeDiff = (DateTime.Now - _lastUpdate).TotalSeconds;

        StateHelper.UpdateGameplayState(timeDiff);
        UpdateGameplayScreenState();
        CheckOutroState();
        UpdateBackground();
        UpdateScrollSpeeds();
        UpdateGameplayStateRecorder();
        UpdateSectionTracker();
        _lastUpdate = DateTime.Now;
    }

    private void UpdateGameplayStateRecorder()
    {
        var recorder = CoreManager.GameplayStateRecorder;
        if (recorder.NeedsUpdate(SongPositionInBeats))
        {
            recorder.Add(SongPositionInBeats, StateValues);
        }
    }

    private void UpdateScrollSpeeds()
    {
        foreach (var manager in NoteManagers)
        {
            var player = _playerManager.GetLocalPlayers().SingleOrDefault(e => e.Slot == manager.Slot);
            if (player == null)
            {
                continue;
            }

            manager.ScrollSpeed = player.GetCurrentScrollSpeed(StateValues.Multiplier);
        }
    }

    private void UpdateBackground()
    {
        var backgroundSpeed = Math.Min(1.0, StateValues.Multiplier);

        _backgroundManager.SetSpeedMultiplier((float)backgroundSpeed);
        _backgroundManager.SetBeatNumber(_songManager.GetSongPositionInBeats());
    }

    private void CheckOutroState()
    {
        if (DateTime.Now > _outroTime)
        {
            SceneTransition(GameScene.Evaluation);
        }
    }

    private void UpdateGameplayScreenState()
    {
        if (GameplayState == GameplayScreenState.NotStarted || GameplayState == GameplayScreenState.Paused || GameplayState == GameplayScreenState.Outro)
        {
            return;
        }

        // Note: Audio clip will rewind automatically once it is done playing.
        if (SongPosition < 0 && _songManager.IsSongPlaying)
        {
            GameplayState = GameplayScreenState.Intro;
        }
        else if (SongPosition > _songManager.GetPlayableLength())
        {
            Debug.Log("Song Complete. Entering Outro State");
            GameplayState = GameplayScreenState.Outro;
            CoreManager.SongManager.StartSongFade();
            _outroTime = DateTime.Now.AddSeconds(OUTRO_TIME);
            CoreManager.LastTeamScore = GetTeamScore();
            DisplayFullComboAnimations();
            SendNetFullComboResults();
            EndSection();
        }
        else
        {
            GameplayState = GameplayScreenState.Playing;
        }

    }

    private void UpdateSectionTracker()
    {
        SectionTracker.UpdateSection();
    }

    private void DisplayFullComboAnimations()
    {
        var playSfx = false;
        foreach (var player in _playerManager.GetLocalPlayers())
        {
            var fullComboType = player.GetFullComboType();
            var noteManager = GetNoteManager(player.Slot);

            if (fullComboType == FullComboType.None)
            {
                continue;
            }

            noteManager.DisplayFullComboAnimation(fullComboType);
            playSfx = true;
        }

        if (playSfx)
        {
            PlaySfx(SoundEvent.Gameplay_FullCombo);
        }
    }

    private void SendNetFullComboResults()
    {
        if (!CoreManager.IsNetGame)
        {
            return;
        }

        var result = new FullComboResultSetDto
        {
            FullComboResults = _playerManager.GetLocalPlayers().Select(e => new FullComboResultDto
            {
                NetId = CoreManager.NetId,
                PlayerSlot = e.Slot,
                FullComboType = e.GetFullComboType()
            }).ToArray()
        };

        CoreManager.ServerNetApi.SendNetFullComboResultServerRpc(result);
    }

    private void SongManager_SongLoaded()
    {
        _isSongLoading = false;
        UpdatePlayersState(PlayerState.Gameplay_ReadyToStart);
        var songLoadTime = DateTime.Now - _songLoadStart;
        Debug.Log(string.Format("Song loaded in {0:F0}ms", songLoadTime.TotalMilliseconds));
        CalculateStarScoresFromSongData();
        CoreManager.GameplayStateRecorder.Init(_songManager.GetSongEndInBeats());

        // Send the max possible base score (calculated above) to each client so that they can calculate stars earned correctly.
        SendNetGameplayStateValuesUpdate(StateValues.AsDto());
        TryToStartSong();
    }

    private void SongManager_SongLoadFailed()
    {
        _isSongLoading = false;
        CoreManager.SongLibrary.MissingSongs.Add(_songManager.CurrentSong.ID);
        CoreManager.SongLibrary.UpdateAvailableSongs();
        SceneTransition(GameScene.SongSelect);
    }

    private void TryToStartSong()
    {
        if (_isSongLoading || !_startSignalReceived)
        {
            return;
        }

        GameplayState = GameplayScreenState.Intro;
        _songManager.StartSong();
        UpdatePlayersState(PlayerState.Gameplay_Playing);
    }

    void Update()
    {

        // Avoids a race condition where this method could be called before the song has loaded (especially when restarting a song).
        if (_isSongLoading)
        {
            return;
        }

        foreach (var noteManager in NoteManagers)
        {
            noteManager.SongPosition = SongPosition;
            noteManager.SongPositionInBeats = SongPositionInBeats;
            noteManager.UpdateNotes();
        }

    }
    public override void OnPlayerInput(InputEvent inputEvent)
    {
        if (PauseMenu.isActiveAndEnabled)
        {
            HandlePauseMenuInput(inputEvent);
            return;
        }

        var player = _playerManager.GetLocalPlayer(inputEvent.Player);
        var isPauseEvent = inputEvent.Action == InputAction.Pause || inputEvent.Action == InputAction.Back;

        // Ignore input events from players who have AutoPlay enabled, unless it's a pause event. These players should still be allowed to pause the game.
        if (player.AutoPlayEnabled && !isPauseEvent)
        {
            return;
        }

        OnGameplayPlayerInput(inputEvent, isPauseEvent);
    }

    public void OnGameplayPlayerInput(InputEvent inputEvent, bool isPauseEvent = false)
    {
        var player = _playerManager.GetLocalPlayer(inputEvent.Player);
        if (inputEvent.IsPressed)
        {
            if (isPauseEvent)
            {
                PauseGame(inputEvent.Player, true);
                return;
            }

            if (inputEvent.Action == InputAction.Turbo)
            {
                ToggleTurbo(player);
                return;
            }

            HandleNoteInput(inputEvent, player);
        }
        else
        {
            HandlePlayerReleaseInput(inputEvent);
        }
    }

    private void HandleNoteInput(InputEvent inputEvent, Player player)
    {
        var noteType = NoteUtils.GetNoteTypeForInput(inputEvent.Action);

        var noteManager = GetNoteManager(inputEvent.Player);
        var lane = NoteUtils.GetNoteLane(noteType.Value);

        if (noteType != null && noteManager != null)
        {
            var playerHudManager = HudManager.GetPlayerHudManager(player.Slot);
            playerHudManager.FlashLane(lane);
            var note = noteManager.FindNextNote(noteType.Value, true);

            if (note != null)
            {
                // Note was hit. Apply a hit result.
                var allowCrit = _playerManager.GetLocalPlayer(inputEvent.Player).TurboActive;

                var deviation = SongPosition - note.AbsoluteTime;

                var hitResult = _hitJudge.GetHitResult(deviation, inputEvent.Player, player.Difficulty, lane, note.NoteType, note.NoteClass, allowCrit, player.EffectiveAutoPlaySkillLevel);
                hitResult.NetId = CoreManager.NetId;
                TryBoostHitResult(hitResult);
                ApplyHitResult(hitResult);

                if (note.NoteClass == NoteClass.Hold)
                {
                    noteManager.OnNoteHeld(note.Lane);
                    playerHudManager.DisplayHeldNote(note.EndNote);
                }

                if (hitResult.JudgeResult < JudgeResult.Ok)
                {
                    playerHudManager.FlashNoteHit(lane);
                }

                noteManager.RemoveNote(note);
            }
            else
            {
                // If the player has no notes on the Top lane (LB, RB), and they pressed that lane, ignore it.
                if (!noteManager.TopLaneEnabled && lane == 0)
                {
                    return;
                }

                // Check for WRONG judgement
                note = noteManager.FindNextNote(true);
                if (note != null)
                {
                    var hitResult = _hitJudge.GetWrongResult(lane, inputEvent.Player, player.Difficulty);
                    hitResult.NetId = CoreManager.NetId;
                    ApplyHitResult(hitResult);
                }
            }
        }
    }

    public override void OnDeviceLost(DeviceLostArgs args)
    {
        PauseGame(args.Player, true);
    }

    private void ToggleTurbo(Player player)
    {
        var activating = !player.TurboActive;
        if (StateValues.Energy < StateHelper.MIN_ENERGY_FOR_TURBO && activating)
        {
            return;
        }

        else if (!activating)
        {
            PlaySfx(SoundEvent.Gameplay_TurboOff);
            StateValues.Energy -= StateHelper.MIN_ENERGY_FOR_TURBO;
            player.ToggleTurbo();
        }
        else
        {
            PlaySfx(SoundEvent.Gameplay_TurboOn);
            player.ToggleTurbo();
        }

        GetNoteManager(player.Slot).TurboActive = player.TurboActive;
        HudManager.UpdateEnergyMeter(_playerManager.AnyTurboActive());
    }

    private bool _autoTurboQueued = false;
    private void CheckAutoTurbo()
    {
        if (_autoTurboQueued)
        {
            return;
        }

        if (StateValues.Energy == StateValues.MaxEnergy)
        {
            _autoTurboQueued = true;
            StartCoroutine(AutoEnableTurboCoroutine());
            return;
        }
    }

    private IEnumerator AutoEnableTurboCoroutine()
    {
        // Delay slightly to ensure auto turbo works correctly in Network games.
        yield return new WaitForSeconds(1.0f);

        _autoTurboQueued = false;
        if (StateValues.Energy < StateHelper.MIN_ENERGY_FOR_TURBO)
        {
            yield break;
        }

        int affectedPlayers = 0;
        foreach (var player in _playerManager.GetLocalPlayers().Where(e => e.AutoTurboEnabled))
        {
            if (!player.TurboActive)
            {
                affectedPlayers++;
            }
            player.TurboActive = true;
            GetNoteManager(player.Slot).TurboActive = true;
        }

        if (affectedPlayers > 0)
        {
            HudManager.UpdateEnergyMeter(_playerManager.AnyTurboActive());
            PlaySfx(SoundEvent.Gameplay_TurboOn);
        }
    }

    private void HandlePlayerReleaseInput(InputEvent inputEvent)
    {
        var noteType = NoteUtils.GetNoteTypeForInput(inputEvent.Action);

        if (noteType == null)
        {
            return;
        }

        var player = _playerManager.GetLocalPlayer(inputEvent.Player);
        var playerHudManager = HudManager.GetPlayerHudManager(inputEvent.Player);
        var lane = NoteUtils.GetNoteLane(noteType.Value);

        var noteManager = GetNoteManager(inputEvent.Player);

        var releaseNote = noteManager.OnNoteReleased(lane);

        if (releaseNote != null)
        {
            var allowCrit = _playerManager.GetLocalPlayer(inputEvent.Player).TurboActive;

            var deviation = SongPosition - releaseNote.AbsoluteTime;

            var hitResult = _hitJudge.GetHitResult(deviation, inputEvent.Player, player.Difficulty, lane, releaseNote.NoteType, releaseNote.NoteClass, allowCrit, player.EffectiveAutoPlaySkillLevel);
            hitResult.NetId = CoreManager.NetId;
            TryBoostHitResult(hitResult);
            ApplyHitResult(hitResult);

            if (hitResult.JudgeResult < JudgeResult.Ok)
            {
                playerHudManager.FlashNoteHit(lane);
            }
        }

        playerHudManager.ReleaseLane(lane);
    }

    private void TryBoostHitResult(HitResult hitResult)
    {
        if (hitResult.JudgeResult != JudgeResult.Cool)
        {
            return;
        }

        if (CoreManager.IsNetGame)
        {
            // For Network games, TryBoostAlly() is called from OnNetHitResult.
            return;
        }

        var boostResult = _allyBoostManager.TryBoostAlly(hitResult);
    }

    private void HandlePauseMenuInput(InputEvent inputEvent)
    {
        PauseMenu.HandleInput(inputEvent);
    }

    private void PauseGame(int player, bool pause)
    {

        if (pause)
        {
            if (GameplayState == GameplayScreenState.Outro)
            {
                return;
            }
            PauseMenu.Show(player, CoreManager.IsNetGame, CoreManager.IsHost);
            TryPauseSong(true);

            foreach (var phudManager in HudManager.PlayerHudManagers)
            {
                phudManager.ReleaseAllLanes();
            }
        }
        else
        {

            if (player != PauseMenu.Player)
            {
                return;
            }
            PauseMenu.Hide();
            TryPauseSong(false);
        }
    }

    private void TryPauseSong(bool paused)
    {
        if (CoreManager.IsNetGame)
        {
            return;
        }

        if (paused)
        {
            GameplayState = GameplayScreenState.Paused;
            _songManager.PauseSong(true);
        }
        else
        {
            GameplayState = GameplayScreenState.Playing;
            _songManager.PauseSong(false);
        }
    }

    private void PauseMenuItemSelected(MenuEventArgs args)
    {
        switch (args.SelectedItem)
        {
            case "Continue":
                PauseGame(args.Player, false);
                break;
            case "Restart":
                SceneTransition(GameScene.Gameplay);
                break;
            case "Change Difficulty":
                SceneTransition(GameScene.DifficultySelect);
                break;
            case "Exit Song":
                SceneTransition(GameScene.SongSelect);
                break;
            case "Abort Song":
                Debug.Assert(CoreManager.IsNetGame);
                CoreManager.ServerNetApi.AbortCurrentSongServerRpc();
                break;
            case "Disconnect":
                Debug.Assert(CoreManager.IsNetGame && !CoreManager.IsHost);
                // MainMenuScene will shut down NetworkManager.
                CoreManager.SongManager.StopSong();
                SceneTransition(GameScene.MainMenu);
                break;
        }
    }

    private NoteManager GetNoteManager(int player)
    {
        return NoteManagers.FirstOrDefault(e => e.Slot == player);
    }

    public override void OnPlayerControlsChanged(ControlsChangedArgs args)
    {
        var noteManager = GetNoteManager(args.Player);
        noteManager.ApplyNoteSkin(args.ControllerType);
    }

    private void ApplyHitResult(HitResult hitResult)
    {
        var player = _playerManager.GetLocalPlayer(hitResult.PlayerSlot);
        _playerManager.ApplyHitResult(hitResult, hitResult.PlayerSlot);

        if (!CoreManager.IsNetGame)
        {
            _allyBoostManager.AddTicksFromHitResult(hitResult);
        }

        _playerManager.UpdateRankings();
        SendNetPlayerScoreUpdate(player);
        CoreManager.ServerNetApi.ApplyHitResultServerRpc(hitResult);

        if (!CoreManager.IsNetGame)
        {
            ApplyHitResultToTeam(hitResult);
        }
    }

    private void ApplyHitResultToTeam(HitResult hitResult)
    {
        if (!CoreManager.IsHost)
        {
            return;
        }

        StateHelper.ApplyHitResult(hitResult);
        StateHelper.UpdateTeamCombo(hitResult.JudgeResult);
        CheckAutoTurbo();
        SendNetGameplayStateValuesUpdate(StateValues.AsDto());
    }

    private void StartLoadingSong(SongData selectedSongData)
    {
        _songLoadStart = DateTime.Now;
        _isSongLoading = true;
        _songManager.LoadSong(selectedSongData, SongManager_SongLoaded, SongManager_SongLoadFailed);
        HudManager.SongTitleText = selectedSongData.Title + " " + selectedSongData.Subtitle;
    }

    public void OnNoteMissed(Note note, int player)
    {
        var diff = _playerManager.GetLocalPlayer(player).Difficulty;
        var result = _hitJudge.GetMissResult(note.Lane, player, diff);
        result.NetId = CoreManager.NetId;
        ApplyHitResult(result);
    }

    private TeamScore GetTeamScore()
    {
        return new TeamScore
        {
            SongId = _songManager.CurrentSong.ID,
            SongTitle = string.Format("{0} {1}", _songManager.CurrentSong.Title, _songManager.CurrentSong.Subtitle),
            SongArtist = _songManager.CurrentSong.Artist,
            SongVersion = _songManager.CurrentSong.Version,
            DateTime = DateTime.Now,
            MaxMultiplier = StateValues.MaxMultiplier,
            MaxTeamCombo = StateValues.MaxTeamCombo,
            FullComboType = GetTeamFullComboType(),
            NumPlayers = _playerManager.Players.Count(e => e.IsParticipating),
            Category = StateValues.TeamScoreCategory,
            Score = StateValues.Score,
            Stars = StateValues.Stars,
            Invalid = !CoreManager.PlayerManager.IsValidHighScoreTeam()
        };
    }

    private FullComboType GetTeamFullComboType()
    {
        var maxPossibleCombo = SongStarScoreValues.TotalNotes;
        if (StateValues.MaxTeamCombo == maxPossibleCombo)
        {
            return FullComboType.FullCombo;
        }
        if (StateValues.MaxTeamCombo >= maxPossibleCombo / 2)
        {
            return FullComboType.SemiFullCombo;
        }
        return FullComboType.None;
    }

    public override void OnNetPlayerListUpdated(bool playerJoined, bool playerLeft)
    {
        base.OnNetPlayerListUpdated(playerJoined, playerLeft);
        NetworkPlayerList.RefreshAll();
    }

    public override void OnNetPlayerUpdated(Player player)
    {
        base.OnNetPlayerUpdated(player);
        NetworkPlayerList.Refresh(player);
    }

    public override void OnNetPlayerScoreUpdated(Player player)
    {
        base.OnNetPlayerScoreUpdated(player);
        NetworkPlayerList.Refresh(player);
    }

    public override void OnNetStartSongSignal()
    {
        base.OnNetStartSongSignal();
        _startSignalReceived = true;
        TryToStartSong();
    }

    public override void OnNetPlayerTurboStarted(Player player)
    {
        PlaySfx(SoundEvent.Gameplay_TurboOnNetwork);
    }

    public override void OnNetGameplayStateValuesUpdated(GameplayStateValuesDto dto)
    {
        base.OnNetGameplayStateValuesUpdated(dto);
        StateValues.CopyValues(dto);
        HudManager.UpdateEnergyMeter(_playerManager.AnyTurboActive());
        CheckAutoTurbo();
        if (CoreManager.IsHost)
        {
            return;
        }
        HudManager.StarMeter.Value = StateValues.Stars;
    }

    public override void OnNetHitResult(HitResult hitResult)
    {
        base.OnNetHitResult(hitResult);

        if (CoreManager.IsHost)
        {
            _allyBoostManager.AddTicksFromHitResult(hitResult);
        }
        if (hitResult.JudgeResult == JudgeResult.Cool)
        {
            _allyBoostManager.TryBoostAlly(hitResult);
        }
        ApplyHitResultToTeam(hitResult);
    }

    public void SendNetHitResult(HitResult hitResult)
    {
        if (!CoreManager.IsNetGame)
        {
            return;
        }

        CoreManager.ServerNetApi.ApplyHitResultServerRpc(hitResult);
    }

    public void SendNetGameplayStateValuesUpdate(GameplayStateValuesDto dto)
    {
        if (!CoreManager.IsNetGame || !CoreManager.IsHost)
        {
            return;
        }

        CoreManager.ClientNetApi.ReceiveNetGameplayStateValuesClientRpc(dto);
    }

    public override void OnNetReceiveSectionResult(SectionResultSetDto dto)
    {
        DisplaySectionResults(dto);
    }

    public override void OnNetReceiveFullComboResult(FullComboResultSetDto dto)
    {
        NetworkPlayerList.DisplayFullComboResults(dto);
    }
    public void SendNetGameplaySectionResult(SectionResultSetDto dto)
    {
        if (!CoreManager.IsNetGame || !CoreManager.IsHost)
        {
            return;
        }
        CoreManager.ClientNetApi.ReceiveNetGameplaySectionResultClientRpc(dto);
    }

    public override void OnNetAbortCurrentSong()
    {
        base.OnNetAbortCurrentSong();
        Debug.Log("Received abort song signal from host.");
        UpdatePlayersState(PlayerState.SelectSong);
        SceneTransition(GameScene.SongSelect);
    }

    public override void OnNetShutdown()
    {
        _songManager.PauseSong(true);
        base.OnNetShutdown();
    }


    public override void OnNetAllyBoostApplied(AllyBoostAppliedDto dto)
    {
        Debug.Log($"OnNetAllyBoostApplied: Provider: {dto.ProviderNetId}-{dto.ProviderPlayerSlot}, Receiver: {dto.ReceiverNetId}-{dto.ReceiverPlayerSlot}, Lane: {dto.Lane}, Result: {dto.DeviationResult}");
        _playerManager.ApplyNetAllyBoost(dto);
        DisplayAppliedAllyBoost(dto);
        base.OnNetAllyBoostApplied(dto);
    }

    private void DisplayAppliedAllyBoost(AllyBoostAppliedDto dto)
    {
        if (dto.ReceiverNetId != CoreManager.NetId)
        {
            return;
        }
        var player = _playerManager.GetLocalPlayer(dto.ReceiverPlayerSlot);
        if (player.HudManager != null)
        {
            player.HudManager.ShowAllyBoost(dto.Lane);
        }

    }

    public override void OnNetAllyBoostPlayerStateChanged(AllyBoostPlayerStateDto dto)
    {
        _allyBoostManager.CopyValues(dto);
    }

    public void EndSection()
    {
        if (!CoreManager.IsHost)
        {
            return;
        }

        SectionResultSetDto result = BuildSectionResults();

        SendNetGameplaySectionResult(result);
        StateHelper.ApplySectionResults(result);
        SendNetGameplayStateValuesUpdate(StateValues.AsDto());

        if (!CoreManager.IsNetGame)
        {
            DisplaySectionResults(result);
        }

    }

    public SectionResultSetDto BuildSectionResults()
    {
        var temp = new List<SectionResultDto>();
        var result = new SectionResultSetDto
        {
            SectionIndex = _songManager.GetCurrentSectionIndex() - 1
        };
        foreach (var player in _playerManager.Players)
        {
            temp.Add(player.EndSection());
        }

        result.SectionResults = temp.ToArray();
        return result;
    }

    public void DisplaySectionResults(SectionResultSetDto resultSet)
    {
        var localResults = resultSet.SectionResults.Where(e => e.NetId == this.CoreManager.NetId).ToArray();

        foreach (var result in localResults)
        {
            var player = _playerManager.GetLocalPlayer(result.PlayerSlot);
            if (player.HudManager != null)
            {
                player.HudManager.ShowSectionResult(result.JudgeResult);
            }

            // In Network games, clients do not record section result percentages. Use the result provided by the host instead.
            if (!CoreManager.IsHost)
            {
                player.ForceEndSection(result.SectionAccuracy);
            }
        }

        if (NetworkPlayerList.isActiveAndEnabled)
        {
            NetworkPlayerList.DisplaySectionResults(resultSet);
        }
    }
}
