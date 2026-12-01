using System;
using UnityEngine;
using UnityEngine.UI;

public class PlayerJoinFrame : MonoBehaviour
{

    public PlayerJoinOptionsFrame OptionsFrame;
    public PlayerJoinProfileSelectFrame ProfileSelectFrame;
    public PlayerJoinRivalSelectFrame RivalSelectFrame;
    public PlayerJoinProfileCreateFrame ProfileCreateFrame;

    public Text TxtPlayerName;

    public PlayerState[] PageStates = { PlayerState.NotPlaying, PlayerState.PlayerJoin_SelectProfile, PlayerState.PlayerJoin_CreateProfile, PlayerState.PlayerJoin_SelectRival, PlayerState.PlayerJoin_Options, PlayerState.PlayerJoin_Ready };
    public GameObject[] Pages;

    public Player Player;
    public ExpMeter ExpMeter;
    public bool AllowAutoPlay;

    public PlayerState State
    {
        get
        {
            return Player?.PlayerState ?? PlayerState.NotPlaying;
        }
        set
        {
            if (Player == null)
            {
                return;
            }

            var valueChanged = Player.PlayerState != value;

            Player.PlayerState = value;
            _playerJoinManager.RefreshPlayerList();

            DisplayCurrentPage(value);

            if (valueChanged)
            {
                SendNetUpdate();
            }
        }
    }

    private PlayerManager _playerManager;
    private PlayerJoinManager _playerJoinManager;
    public Color ErrorMessageColor = new Color(1.0f, 0.5f, 0.5f);

    [Header("Sounds")]
    public SoundEventProvider SoundEventProvider;

    public event EventHandler PlayerLeft;

    void Awake()
    {
        _playerManager = FindObjectOfType<PlayerManager>();
        _playerJoinManager = FindObjectOfType<PlayerJoinManager>();
        Helpers.AutoAssign(ref SoundEventProvider);
        DisplayCurrentPage(PlayerState.NotPlaying);
    }

    public void Refresh()
    {
        if (Player == null)
        {
            TxtPlayerName.text = "";
            ExpMeter.Hide();
            return;
        }
        TxtPlayerName.text = Player.Name;
        TxtPlayerName.color = Player.PlayerTextColor;
        if (State == PlayerState.PlayerJoin_Options || State == PlayerState.PlayerJoin_Ready)
        {
            TxtPlayerName.Show();
            ExpMeter.Show();
        }
        else
        {
            TxtPlayerName.Hide();
            ExpMeter.Hide();
        }
        ExpMeter.Exp = Player.Exp;
        OptionsFrame.UpdateMenu();
        ProfileCreateFrame.Reset();
        SendNetUpdate();

    }

    public void SendNetUpdate()
    {
        _playerJoinManager.SendNetPlayerUpdate(this.Player);
    }

    private void DisplayCurrentPage(PlayerState state)
    {
        foreach (var page in Pages)
        {
            page.SetActive(false);
        }

        var idx = Array.IndexOf(PageStates, state);

        if (idx == -1)
        {
            return;
        }
        Pages[idx].SetActive(true);
    }


    public void HandleInput(InputEvent inputEvent)
    {
        switch (State)
        {
            case PlayerState.PlayerJoin_Ready:
                if (inputEvent.Action == InputAction.B || inputEvent.Action == InputAction.Back)
                {
                    Player.PlayerState = PlayerState.PlayerJoin_Options;
                    State = PlayerState.PlayerJoin_Options;
                    SoundEventProvider.PlaySfx(SoundEvent.SelectionCancelled, Player.LocalSlot);
                }
                break;
            case PlayerState.PlayerJoin_Options:
                HandleInputOptionsPage(inputEvent);
                break;
            case PlayerState.PlayerJoin_SelectProfile:
                ProfileSelectFrame.HandleInput(inputEvent);
                break;
            case PlayerState.PlayerJoin_SelectRival:
                RivalSelectFrame.HandleInput(inputEvent);
                break;
            case PlayerState.PlayerJoin_CreateProfile:
                ProfileCreateFrame.HandleInput(inputEvent);
                break;
        }
    }

    private void HandleInputOptionsPage(InputEvent inputEvent)
    {
        OptionsFrame.HandleInput(inputEvent);
    }

    public void RemovePlayer()
    {
        SoundEventProvider.PlaySfx(SoundEvent.SelectionCancelled, Player.LocalSlot);
        PlayerLeft?.Invoke(this, null);
    }

    public void AssignPlayer(Player player, bool withSfx)
    {
        this.Player = player;
        this.ProfileSelectFrame.PopulateProfileList();
        this.State = string.IsNullOrEmpty(player.ProfileId) ? PlayerState.PlayerJoin_SelectProfile : PlayerState.PlayerJoin_Options;

        if (withSfx)
        {
            PlayConfirmedSfx();
        }

        this.Refresh();
    }

    public void TrySetProfileToPlayer(ProfileData profileData)
    {

        if (!_playerManager.ProfileAvailable(profileData.ID, this.Player.Slot))
        {
            SoundEventProvider.PlaySfx(SoundEvent.Mistake, Player.LocalSlot);
            ProfileSelectFrame.Error = "The selected profile is in use by another player.";
            return;
        }

        ProfileSelectFrame.Error = null;
        this.Player.ProfileData = profileData;

        var useControllerNoteLabels = _playerJoinManager.CoreManager.Settings.AutoSetNoteLabelsFromController;
        this.Player.AutoSetLabelSkin(useControllerNoteLabels);

        State = PlayerState.PlayerJoin_Options;
        //PlayConfirmedSfx();
        Refresh();
    }

    public void TrySetRivalToPlayer(ProfileData profileData)
    {
        if (profileData.ID == Player.ProfileId && profileData.ID != null)
        {
            SoundEventProvider.PlaySfx(SoundEvent.Mistake, Player.LocalSlot);
            RivalSelectFrame.Error = "You cannot select yourself as a rival! Choose another profile.";
            return;
        }

        RivalSelectFrame.Error = null;
        this.Player.ProfileData.RivalID = profileData.ID;

        State = PlayerState.PlayerJoin_Options;
        //PlayConfirmedSfx();
        Refresh();
    }

    public void PlaySfx(SoundEvent soundEvent)
    {
        SoundEventProvider.PlaySfx(soundEvent, Player.LocalSlot);
    }

    public void PlayConfirmedSfx()
    {
        SoundEventProvider.PlaySfx(SoundEvent.SelectionConfirmed, Player.LocalSlot);
    }

    public void ToggleMenuOptions(bool showMomentum, bool showAllyBoost, bool showSectionDifficulty, bool showLaneOrder, bool showMAutoPlaySkill)
    {
        OptionsFrame.ToggleMenuOptions(showMomentum, showAllyBoost, showSectionDifficulty, showLaneOrder, showMAutoPlaySkill);
    }


}
