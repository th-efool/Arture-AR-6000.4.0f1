
using System;
using System.ComponentModel;
using System.Reflection;

public enum MachineType
{
    CentrifugalWaterPump,
    CNC
}

public static class MachineDefinitions
{
    public enum CentrifugalWaterPump
    {
        [Description("Converts electrical energy into rotational mechanical power to drive the pump.")]
        ElectricMotor,

        [Description("Houses the electrical terminals used to connect the motor power supply.")]
        MotorTerminalBox,

        [Description("Protects the motor cooling fan while allowing airflow.")]
        MotorCoolingFanCover,

        [Description("Transfers rotational torque from the motor to the pump shaft.")]
        ShaftCoupling,

        [Description("Covers the rotating coupling to protect against accidental contact.")]
        CouplingGuard,

        [Description("Encloses the impeller chamber and directs water toward the discharge.")]
        PumpCasing,

        [Description("Rotates to transfer energy to the water, increasing its velocity and pressure.")]
        Impeller,

        [Description("Transfers torque from the coupling to the impeller.")]
        PumpShaft,

        [Description("Supports the shaft bearings and helps maintain shaft alignment.")]
        BearingHousing,

        [Description("Connects the pump inlet to the incoming water pipe.")]
        SuctionFlange,

        [Description("Connects the pump outlet to the outgoing water pipe.")]
        DischargeFlange,

        [Description("Provides a common mounting platform for the motor and pump.")]
        Baseplate,

        [Description("Supports and secures the motor or pump assembly to the baseplate.")]
        MountingFoot,

        [Description("Fastens machine components and mounting supports to the baseplate.")]
        MountingBolt
    }

    public enum CNC
    {
        [Description("Rotates the cutting tool during machining operations.")]
        Spindle,

        [Description("Holds and secures the workpiece or tooling, depending on machine configuration.")]
        Chuck,

        [Description("Circulates coolant to assist cutting and heat removal.")]
        CoolantPump,

        [Description("Holds or indexes cutting tools for machining operations.")]
        ToolTurret
    }

    /// <summary>
    /// The component enum for a machine type: the nested enum in <see cref="MachineDefinitions"/> with the same name.
    /// Adding a machine type therefore needs only two things: a <see cref="MachineType"/> value and a nested enum of the
    /// same name (with [Description] on each part). No switch to update.
    /// </summary>
    public static Type GetComponentEnumType(MachineType machineType)
    {
        Type nested = typeof(MachineDefinitions).GetNestedType(machineType.ToString(), BindingFlags.Public);
        if (nested != null && nested.IsEnum) return nested;
        throw new ArgumentOutOfRangeException(nameof(machineType), machineType,
            $"No component enum 'MachineDefinitions.{machineType}'. Add a public nested enum with that exact name.");
    }

    /// <summary>Machine type from its name (as written in Resources/MachineCatalog.json); false when unknown.</summary>
    public static bool TryParseMachineType(string name, out MachineType type)
    {
        return Enum.TryParse(name?.Trim() ?? "", true, out type) && Enum.IsDefined(typeof(MachineType), type);
    }

    public static Array GetComponentValues<TComponent>()
        where TComponent : Enum
    {
        return Enum.GetValues(typeof(TComponent));
    }

    public static Array GetComponentValues(MachineType machineType)
    {
        return Enum.GetValues(GetComponentEnumType(machineType));
    }

    public static string GetComponentDescription(Enum component)
    {
        FieldInfo field = component.GetType().GetField(
            component.ToString());

        DescriptionAttribute attribute =
            Attribute.GetCustomAttribute(
                field, typeof(DescriptionAttribute))
            as DescriptionAttribute;

        return attribute?.Description ?? string.Empty;
    }
}
