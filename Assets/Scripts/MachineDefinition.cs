
using System;
using System.ComponentModel;
using System.Reflection;

// Append new types at the end: MachineProfile serializes the numeric value.
public enum MachineType
{
    CentrifugalWaterPump,
    CNC,
    ReciprocatingAirCompressor,
    BeltConveyor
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

    // CNC turning centre (lathe). Values are serialized by number: append only.
    public enum CNC
    {
        [Description("Main spindle: turns the chuck and the workpiece at the programmed speed.")]
        Spindle,

        [Description("Hydraulic three-jaw chuck that clamps the workpiece on the spindle nose.")]
        Chuck,

        [Description("Pumps cutting coolant from the tank to the nozzle to cool the cut and flush chips.")]
        CoolantPump,

        [Description("Indexing turret that holds the cutting tools and swings the next tool into position.")]
        ToolTurret,

        [Description("Rigid cast bed with hardened guideways that carry the carriage and tailstock.")]
        Bed,

        [Description("Houses the spindle bearings and the spindle drive.")]
        Headstock,

        [Description("Supports the free end of long workpieces with a live centre; slides along the bed.")]
        Tailstock,

        [Description("Moves the turret along the bed (Z axis) and across it (X axis) on ball screws.")]
        Carriage,

        [Description("CNC control and operator panel: program, jog, cycle start, feed hold and emergency stop.")]
        ControlPanel,

        [Description("Interlocked sliding guard; the spindle cannot run in automatic mode while it is open.")]
        SafetyDoor,

        [Description("Collects chips and coolant under the cutting area; empty it before it overflows.")]
        ChipTray,

        [Description("Holds the coolant supply; check level and concentration daily.")]
        CoolantTank,

        [Description("Red mushroom-head button that stops all axes and the spindle immediately.")]
        EmergencyStop
    }

    public enum ReciprocatingAirCompressor
    {
        [Description("Pressure vessel that stores compressed air and smooths out demand.")]
        ReceiverTank,

        [Description("Drives the compressor pump through the belt.")]
        ElectricMotor,

        [Description("Two-stage cylinder block where pistons compress the intake air.")]
        CompressorPump,

        [Description("Holds the intake and discharge valves on top of each cylinder; runs hot.")]
        CylinderHead,

        [Description("Covers the drive belt and pulleys; never run the compressor with it removed.")]
        BeltGuard,

        [Description("Large pulley with fan spokes that drives the crankshaft and cools the cylinders.")]
        Flywheel,

        [Description("Filters dust out of the intake air; clean or replace it regularly.")]
        AirIntakeFilter,

        [Description("Finned tube that cools the compressed air before it enters the tank.")]
        Aftercooler,

        [Description("Starts the motor at the cut-in pressure and stops it at the cut-out pressure.")]
        PressureSwitch,

        [Description("Shows the tank pressure.")]
        PressureGauge,

        [Description("Opens automatically if the tank pressure goes above its set limit.")]
        SafetyValve,

        [Description("Drains condensed water from the bottom of the tank; open it daily.")]
        DrainValve,

        [Description("Outlet valve that feeds the plant air line.")]
        OutletValve,

        [Description("Feet that hold the tank level and are bolted to the floor through anti-vibration pads.")]
        MountingFeet
    }

    public enum BeltConveyor
    {
        [Description("Steel frame that carries the belt, drums and rollers.")]
        Frame,

        [Description("Endless rubber belt that carries the material.")]
        Belt,

        [Description("Powered head drum that pulls the belt.")]
        DriveDrum,

        [Description("Return drum at the tail end; its position sets belt tension.")]
        TailDrum,

        [Description("Carrying rollers that support the loaded belt between the drums.")]
        IdlerRollers,

        [Description("Electric motor that powers the conveyor through the gearbox.")]
        DriveMotor,

        [Description("Reduces motor speed and raises torque for the drive drum.")]
        Gearbox,

        [Description("Screw take-up that moves the tail drum to set belt tension and tracking.")]
        BeltTensioner,

        [Description("Guards along the belt edges that keep material and hands away from pinch points.")]
        SideGuards,

        [Description("Floor stands that hold the conveyor at working height.")]
        SupportLegs,

        [Description("Local start/stop station and motor starter.")]
        ControlBox,

        [Description("Red latching button that stops the conveyor immediately.")]
        EmergencyStop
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
