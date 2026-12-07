using System;
using System.Collections.Generic;
using UnityEngine;

public enum PowerSource
{
    BATTERY,
    APU,
    EXTERNAL
}

[Serializable]
public struct BatteryData
{
    [Min(0f)] public float charge;   // Ah
    [Min(0f)] public float voltage;  // V
    [Min(0f)] public float maxPower; // W
}

[Serializable]
public struct APUData
{
    [Min(0f)] public float voltage;         // V
    [Min(0f)] public float maxPower;        // W
    [Min(0f)] public float fuelConsumption; // kg/s
}

[Serializable]
public struct ExternalPowerData
{
    [Min(0f)] public float voltage;  // V
    [Min(0f)] public float maxPower; // W
}

public interface IElectricalConsumer
{
    bool switchON { get; }
    bool powerAvailable { get; set; }
    float minVoltage { get; }  // V
    float powerDemand { get; } // W
}

// Managed by SystemController; not a separate GameObject component.
[Serializable]
public class ElectricsController
{
    private const string ON = "on";
    private const string OFF = "off";

    [Header("Power sources")]
    [SerializeField] private BatteryData battery;
    [SerializeField] private APUData apu;
    [SerializeField] private ExternalPowerData external;
    [SerializeField] private PowerSource powerSource = PowerSource.BATTERY;

    [Header("Initial switch positions")]
    [SerializeField] private bool battON;
    [SerializeField] private bool apuON;
    [SerializeField] private bool extON;
    [SerializeField] private bool armON;

    private bool apuRunning;
    private FuelController fuel;
    private bool subscribed;

    // Remaining bus power and the total demand actually supplied.
    public bool busEnergized { get; private set; }
    public float busVoltage { get; private set; }
    public float busAvailablePower { get; private set; }
    public float busPowerDemand { get; private set; }

    public PowerSource SelectedPowerSource => powerSource;
    public float BatteryCharge => battery.charge;
    public bool APURunning => apuRunning;
    public bool BatterySwitchON => battON;
    public bool APUSwitchON => apuON;
    public bool ExternalSwitchON => extON;
    public bool ARMSwitchON => armON;
    public float FuelQuantity => fuel != null ? fuel.totalFuel : 0f;

    [Header("Switch references")]
    [SerializeField] private Switch battSwitch;
    [SerializeField] private Switch apuSwitch;
    [SerializeField] private Switch extSwitch;
    [SerializeField] private Switch armSwitch;
    [SerializeField] private Switch selectorSwitch;

    [Header("Animation references")]
    [SerializeField] private Animated battAnim;
    [SerializeField] private Animated apuAnim;
    [SerializeField] private Animated extAnim;
    [SerializeField] private Animated armAnim;
    [SerializeField] private Animated battLight;
    [SerializeField] private Animated apuLight;

    private readonly List<IElectricalConsumer> aircraftSubsystems =
        new List<IElectricalConsumer>();

    public void SubscribeEvents()
    {
        if (subscribed) return;

        if (battSwitch != null) battSwitch.OnSwitchPressed += BatterySwitchPressed;
        if (apuSwitch != null) apuSwitch.OnSwitchPressed += APUSwitchPressed;
        if (extSwitch != null) extSwitch.OnSwitchPressed += ExternalSwitchPressed;
        if (armSwitch != null) armSwitch.OnSwitchPressed += ARMSwitchPressed;
        if (selectorSwitch != null) selectorSwitch.OnSwitchPressed += SelectorPressed;

        subscribed = true;
    }

    public void UnsubscribeEvents()
    {
        if (!subscribed) return;

        if (battSwitch != null) battSwitch.OnSwitchPressed -= BatterySwitchPressed;
        if (apuSwitch != null) apuSwitch.OnSwitchPressed -= APUSwitchPressed;
        if (extSwitch != null) extSwitch.OnSwitchPressed -= ExternalSwitchPressed;
        if (armSwitch != null) armSwitch.OnSwitchPressed -= ARMSwitchPressed;
        if (selectorSwitch != null) selectorSwitch.OnSwitchPressed -= SelectorPressed;

        subscribed = false;
    }

    public void Initialize(FuelController fuelController)
    {
        fuel = fuelController;
        apuRunning = false;
        ResetBus();
        DistributePower();

        SetVisual(battAnim, battON);
        SetVisual(apuAnim, apuON);
        SetVisual(extAnim, extON);
        SetVisual(armAnim, armON);
        UpdateIndicatorLights();
    }

    private void BatterySwitchPressed()
    {
        battON = !battON;
        SetVisual(battAnim, battON);
    }

    private void APUSwitchPressed()
    {
        apuON = !apuON;
        SetVisual(apuAnim, apuON);
    }

    private void ExternalSwitchPressed()
    {
        extON = !extON;
        SetVisual(extAnim, extON);
    }

    private void ARMSwitchPressed()
    {
        armON = !armON;
        SetVisual(armAnim, armON);
    }

    private void SelectorPressed()
    {
        switch (powerSource)
        {
            case PowerSource.BATTERY:
                powerSource = PowerSource.APU;
                break;
            case PowerSource.APU:
                powerSource = PowerSource.EXTERNAL;
                break;
            case PowerSource.EXTERNAL:
                powerSource = PowerSource.BATTERY;
                break;
        }
    }

    public void UpdateElectricalSystem(float deltaTime)
    {
        deltaTime = Mathf.Max(0f, deltaTime);
        ResetBus();

        if (armON)
        {
            UpdateAPU(deltaTime);

            // Only the selected source can energize the bus.
            switch (powerSource)
            {
                case PowerSource.BATTERY:
                    if (IsBatteryAvailable())
                        ConnectBus(battery.voltage, battery.maxPower);
                    break;
                case PowerSource.APU:
                    if (apuRunning)
                        ConnectBus(apu.voltage, apu.maxPower);
                    break;
                case PowerSource.EXTERNAL:
                    if (IsExternalAvailable())
                        ConnectBus(external.voltage, external.maxPower);
                    break;
            }
        }
        else
        {
            apuRunning = false;
        }

        DistributePower();
        UpdateBattery(deltaTime);
        UpdateIndicatorLights();
    }

    public bool IsBatteryAvailable()
    {
        return battON && battery.charge > 0f;
    }

    public bool IsExternalAvailable()
    {
        return extON;
    }

    private void UpdateAPU(float deltaTime)
    {
        if (!apuON || fuel == null || fuel.totalFuel <= 0f)
        {
            apuRunning = false;
            return;
        }

        float consumption = Mathf.Max(0f, apu.fuelConsumption);

        // APU cannot run if the fuel system cannot supply its required flow.
        if (consumption > fuel.MaxOutput)
        {
            apuRunning = false;
            return;
        }

        // Battery or external power is required only for startup.
        if (!apuRunning && (IsBatteryAvailable() || IsExternalAvailable()))
            apuRunning = true;

        if (!apuRunning) return;

        // Withdraw real fuel even when the APU is not selected as the source.
        float requestedMass = consumption * deltaTime;
        float consumedMass = fuel.ConsumeFuel(deltaTime, consumption);

        if (fuel.totalFuel <= 0f ||
            (consumedMass < requestedMass && !Mathf.Approximately(consumedMass, requestedMass)))
            apuRunning = false;
    }

    private void UpdateBattery(float deltaTime)
    {
        if (powerSource != PowerSource.BATTERY || !busEnergized) return;

        float current = busPowerDemand / busVoltage;
        // Convert ampere-seconds to ampere-hours.
        battery.charge = Mathf.Max(0f, battery.charge - current * deltaTime / 3600f);
    }

    private void ResetBus()
    {
        busEnergized = false;
        busVoltage = 0f;
        busAvailablePower = 0f;
        busPowerDemand = 0f;
    }

    private void ConnectBus(float voltage, float maxPower)
    {
        if (voltage <= 0f || maxPower <= 0f) return;

        busVoltage = voltage;
        busAvailablePower = maxPower;
        busEnergized = true;
    }

    private void DistributePower()
    {
        // Registration order defines consumer priority when power is limited.
        for (int i = 0; i < aircraftSubsystems.Count; i++)
        {
            IElectricalConsumer subsystem = aircraftSubsystems[i];
            if (IsMissing(subsystem))
            {
                aircraftSubsystems.RemoveAt(i--);
                continue;
            }

            float demand = subsystem.powerDemand;
            subsystem.powerAvailable = busEnergized
                && subsystem.switchON
                && busVoltage >= subsystem.minVoltage
                && demand >= 0f
                && busAvailablePower >= demand;

            if (!subsystem.powerAvailable) continue;

            busAvailablePower -= demand;
            busPowerDemand += demand;
        }
    }

    public void RegisterConsumer(IElectricalConsumer subsystem)
    {
        if (IsMissing(subsystem) || aircraftSubsystems.Contains(subsystem)) return;
        subsystem.powerAvailable = false;
        aircraftSubsystems.Add(subsystem);
    }

    public void UnregisterConsumer(IElectricalConsumer subsystem)
    {
        if (!aircraftSubsystems.Remove(subsystem)) return;
        if (!IsMissing(subsystem)) subsystem.powerAvailable = false;
    }

    // An interface reference does not otherwise detect destroyed Unity objects.
    private static bool IsMissing(IElectricalConsumer subsystem)
    {
        return subsystem == null ||
            (subsystem is UnityEngine.Object obj && obj == null);
    }

    private void SetVisual(Animated visual, bool state)
    {
        if (visual == null) return;

        string targetState = state ? ON : OFF;
        if (visual.currentState != targetState)
            visual.ChangeAnimationState(targetState);
    }

    private void UpdateIndicatorLights()
    {
        SetVisual(battLight, IsBatteryAvailable());
        SetVisual(apuLight, apuRunning);
    }

    // Clear operational states when the owning controller is disabled.
    public void Shutdown()
    {
        apuRunning = false;
        ResetBus();
        DistributePower();
        SetVisual(apuLight, false);
    }
}
