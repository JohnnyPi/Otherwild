#nullable enable
using System.Collections.Generic;
using System.Linq;
using Godot;
using Otherwild.Game.Ui;
using Otherwild.Sim;
using Otherwild.Sim.Actors;
using Otherwild.Sim.World;

namespace Otherwild.Game;

/// <summary>
/// Devices in the menu, the tooltip and the log (P5d): right-click anywhere in the coastal service yard's controller room
/// while you're in it to fit the main pump regulator, and to switch the main pump on or off. While it runs, the pump
/// house's pump room has a tap: the usual drink and fill entries appear there (<see cref="AddWaterChoices"/>).
/// </summary>
public partial class Main
{
    private void SubscribeToDeviceEvents()
    {
        _sim.PartInstalled += OnPartInstalled;
        _sim.DeviceSwitched += OnDeviceSwitched;
        _sim.DeviceActivated += OnDeviceActivated;
        _sim.DeviceDeactivated += OnDeviceDeactivated;
    }

    private void OnPartInstalled(Actor actor, WorldDevice device, Item part)
    {
        if (actor == _playerActor)
            Say($"You fit the {part.Def.Name} into the {device.Name}.");
    }

    private void OnDeviceSwitched(Actor actor, WorldDevice device, bool on)
    {
        if (actor == _playerActor && !on)
            Say($"You switch the {device.Name} off.");
    }

    private void OnDeviceActivated(Actor? actor, WorldDevice device)
    {
        string tap = device.TapRoom is { } room ? $" Water runs from the tap in the {room.Name.ToLowerInvariant()}: untreated." : "";
        if (actor == _playerActor)
            Say($"You switch the {device.Name} on. It hums into life.{tap}");
        else if (actor is null && NearDevice(device))
            Say($"The power is back: the {device.Name} runs again.{tap}");
    }

    private void OnDeviceDeactivated(Actor? actor, WorldDevice device, bool powerLost)
    {
        if (powerLost && NearDevice(device))
            Say($"The {device.Name} stops: it has lost its power. It will run again when the power comes back.");
    }

    /// <summary>Whether you're in the device's facility, to hear it start and stop.</summary>
    private bool NearDevice(WorldDevice device) => _sim.RoomAt(_playerActor.Position) is { } room && room.SiteIndex == device.Room.SiteIndex;

    /// <summary>
    /// The menu's device entries for a device whose room you stand in, when you right-click in that room: fit each part you
    /// carry that it takes (or say what it lacks), and switch it on or off, with why not if you can't.
    /// </summary>
    private void AddDeviceChoices(List<MenuChoice> choices, TilePos tile)
    {
        foreach (WorldDevice device in _sim.DevicesWithinReach(_playerActor))
        {
            if (_sim.RoomAt(tile)?.Id != device.Room.Id)
                continue;
            int index = device.Index;
            var parts = _playerActor.Inventory.All.Where(i => device.Takes(i.Kind)).ToList();
            foreach (Item part in parts)
            {
                int itemId = part.Id;
                string? why = _sim.InstallRefusal(_playerActor, device, itemId);
                choices.Add(new MenuChoice($"Fit the {part.Def.Name} into the {device.Name}", () => Submit(new InstallPartAction(index, itemId)),
                    why ?? $"about {Duration(DeviceRules.InstallTicks)}", why is null));
            }
            if (parts.Count == 0 && device.MissingPart is { } missing)
                choices.Add(new MenuChoice($"Fit a part into the {device.Name}", () => { }, $"it needs {_sim.Quantity(missing.Item, missing.Quantity)}", false));
            if (device.SwitchedOn)
                choices.Add(new MenuChoice($"Switch the {device.Name} off", () => Submit(new SwitchDeviceAction(index, false)),
                    device.Running ? "it's running" : "it's waiting for power"));
            else
            {
                string? why = _sim.SwitchRefusal(_playerActor, device, on: true);
                choices.Add(new MenuChoice($"Switch the {device.Name} on", () => Submit(new SwitchDeviceAction(index, true)),
                    why ?? (device.TapRoom is { } room ? $"the {room.Name.ToLowerInvariant()}'s tap will run" : null), why is null));
            }
        }
    }

    /// <summary>What the tooltip and "Look" say about a device's room and a running tap.</summary>
    private void AddDeviceFacts(List<(string Text, Color? Color)> facts, TilePos tile)
    {
        AddDeviceRoomFacts(facts, tile);
        if (_sim.TapRunsAt(tile))
            facts.Add(("A tap runs here: water, untreated", HudTheme.Ink));
    }

    private void AddDeviceRoomFacts(List<(string Text, Color? Color)> facts, TilePos tile)
    {
        if (_sim.RoomAt(tile) is not { } room)
            return;
        foreach (WorldDevice device in _sim.WorldDevices)
        {
            if (device.Room.Id != room.Id)
                continue;
            string name = Capitalize(device.Name);
            switch (device.State)
            {
                case DeviceState.Offline:
                    string lacks = device.MissingPart is { } missing ? _sim.Quantity(missing.Item, missing.Quantity) : "a part";
                    facts.Add(($"{name}: offline, it needs {lacks}", HudTheme.Muted));
                    break;
                case DeviceState.Ready:
                    facts.Add(($"{name}: {(device.SwitchedOn ? "switched on, waiting for power" : "ready, switched off")}", HudTheme.Amber));
                    break;
                default:
                    facts.Add(($"{name}: running", HudTheme.Ink));
                    break;
            }
        }
    }
}
