using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class InputDasRouter : MonoBehaviour
{
    public Action<InputEvent> Callback;
    public int PlayerSlot = 0;

    public InputAction[] AllowedInputActions = new InputAction[0];

    [field: SerializeField]
    public Dictionary<InputAction, DateTime> HeldInputActions { get; } = new();

    /// <summary>
    /// Gets or sets how frequently the input events are sent to the callback, in number of events per second.
    /// </summary>
    public int DasRate = 10;

    /// <summary>
    /// Gets or sets the delay before the first repeated input event is sent to the callback, in milliseconds.
    /// </summary>
    public int DasDelay = 500;

    public void OnPlayerInput(InputEvent inputEvent)
    {
        if (inputEvent.IsPressed && !HeldInputActions.ContainsKey(inputEvent.Action))
        {
            HeldInputActions.Add(inputEvent.Action, DateTime.Now.AddMilliseconds(DasDelay));
            RaiseInput(inputEvent.Action);
        }
        else if (!inputEvent.IsPressed && HeldInputActions.ContainsKey(inputEvent.Action))
        {
            HeldInputActions.Remove(inputEvent.Action);
        }
    }

    private void FixedUpdate()
    {
        if (Callback == null)
        {
            return;
        }

        foreach (var action in HeldInputActions.Keys.ToArray())
        {
            if (HeldInputActions[action] > DateTime.Now)
            {
                continue;
            }

            RaiseInput(action);
            var nextCallback = DasRate == 0 ? DateTime.Now : DateTime.Now.AddMilliseconds(1000 / DasRate);
            HeldInputActions[action] = nextCallback;
        }
    }

    private void RaiseInput(InputAction key)
    {
        var ev = new InputEvent()
        {
            Action = key,
            IsPressed = true,
            IsDas = true,
            Player = PlayerSlot
        };
        Callback?.Invoke(ev);
    }

    public bool ShouldHandle(InputEvent inputEvent)
    {
        if (inputEvent.IsDas)
        {
            return false;
        }

        if (AllowedInputActions.Length == 0)
        {
            return true;
        }
        return Array.IndexOf(AllowedInputActions, inputEvent.Action) != -1;
    }
}