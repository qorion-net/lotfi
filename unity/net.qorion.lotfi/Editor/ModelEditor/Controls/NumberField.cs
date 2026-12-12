using System;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// A number field that reads and writes numbers as <c>.fll</c> files do, whatever the machine's culture: a decimal
    /// point, <c>nan</c>, <c>inf</c> and <c>-inf</c>, and the shortest text that reads back to the same value, so showing
    /// a parameter never rounds it. The value is committed on Enter or when the field loses focus; text that is not a
    /// number restores the previous value.
    /// </summary>
    internal sealed class NumberField : TextField
    {
        private double _value;

        public NumberField(string label = null)
            : base(label)
        {
            isDelayed = true;
            AddToClassList("lotfi-number");
            this.RegisterValueChangedCallback(OnTextCommitted);
        }

        /// <summary>Raised with the new value when the user commits a number.</summary>
        public event Action<double> Committed;

        /// <summary>Shows a value; a field being edited keeps what the user is typing.</summary>
        public void SetNumber(double value)
        {
            _value = value;
            if (!IsEditing)
            {
                SetValueWithoutNotify(ModelNumber.Format(value));
            }
        }

        /// <summary>Whether the field has the keyboard focus.</summary>
        public bool IsEditing
        {
            get
            {
                var focused = panel?.focusController?.focusedElement as VisualElement;
                return focused != null && (focused == this || Contains(focused));
            }
        }

        private void OnTextCommitted(ChangeEvent<string> evt)
        {
            evt.StopPropagation();
            if (ModelNumber.TryParse(evt.newValue, out var number))
            {
                var changed = BitConverter.DoubleToInt64Bits(number) != BitConverter.DoubleToInt64Bits(_value);
                _value = number;
                SetValueWithoutNotify(ModelNumber.Format(number));
                if (changed)
                {
                    Committed?.Invoke(number);
                }
            }
            else
            {
                SetValueWithoutNotify(ModelNumber.Format(_value));
            }
        }
    }
}
