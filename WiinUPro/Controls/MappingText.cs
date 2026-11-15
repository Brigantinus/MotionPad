using System.Collections.Generic;
using System.Linq;
using Shared;

namespace WiinUPro
{
    /// <summary>Plain-language (translated) descriptions of assignments for the Mapping page.</summary>
    public static class MappingText
    {
        public static string Describe(AssignmentCollection collection)
        {
            var parts = collection.Assignments.Select(Describe).Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();
            return parts.Count == 0 ? Globalization.Translate("Mapping_Not_Mapped") : string.Join(" + ", parts);
        }

        public static string Describe(IAssignment assignment)
        {
            switch (assignment)
            {
                case XInputButtonAssignment b:
                    return Button(b.Button);
                case XInputAxisAssignment a:
                    return Axis(a.Axis);
                case KeyboardAssignment _:
                    return Globalization.TranslateFormat("Out_Key", assignment.GetDisplayName());
                case MouseAssignment _:
                case MouseButtonAssignment _:
                case MouseScrollAssignment _:
                case MouseAbsoluteAssignment _:
                    return Globalization.TranslateFormat("Out_Mouse", assignment.GetDisplayName());
                case ShiftAssignment _:
                    return Globalization.TranslateFormat("Out_Shift", assignment.GetDisplayName());
                case VJoyAxisAssignment _:
                case VJoyButtonAssignment _:
                case VJoyPOVAssignment _:
                    return "vJoy " + assignment.GetDisplayName();
                default:
                    return assignment?.GetDisplayName() ?? "";
            }
        }

        // Face/shoulder buttons keep their Xbox names in every language; the rest are translated.
        private static readonly Dictionary<X360Button, string> ButtonKeys = new Dictionary<X360Button, string>
        {
            { X360Button.LS, "Out_LS" }, { X360Button.RS, "Out_RS" },
            { X360Button.Start, "Out_Start" }, { X360Button.Back, "Out_Back" }, { X360Button.Guide, "Out_Guide" },
            { X360Button.Up, "Mapping_In_DUp" }, { X360Button.Down, "Mapping_In_DDown" },
            { X360Button.Left, "Mapping_In_DLeft" }, { X360Button.Right, "Mapping_In_DRight" },
        };

        public static string Button(X360Button button)
        {
            return ButtonKeys.TryGetValue(button, out var key) ? Globalization.Translate(key) : button.ToString();
        }

        public static string Axis(X360Axis axis)
        {
            switch (axis)
            {
                case X360Axis.LT: return Globalization.Translate("Out_LT");
                case X360Axis.RT: return Globalization.Translate("Out_RT");
                case X360Axis.LX_Lo: return Globalization.Translate("Out_LX_Lo");
                case X360Axis.LX_Hi: return Globalization.Translate("Out_LX_Hi");
                case X360Axis.LY_Lo: return Globalization.Translate("Out_LY_Lo");
                case X360Axis.LY_Hi: return Globalization.Translate("Out_LY_Hi");
                case X360Axis.RX_Lo: return Globalization.Translate("Out_RX_Lo");
                case X360Axis.RX_Hi: return Globalization.Translate("Out_RX_Hi");
                case X360Axis.RY_Lo: return Globalization.Translate("Out_RY_Lo");
                case X360Axis.RY_Hi: return Globalization.Translate("Out_RY_Hi");
                default: return axis.ToString();
            }
        }
    }
}
