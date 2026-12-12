using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Lotfi.Unity.Editor.ModelEditor
{
    /// <summary>
    /// A vertical divider between two columns that resizes one of them when dragged (UI Toolkit's split view is not
    /// available in every Unity version the package supports).
    /// </summary>
    internal sealed class Splitter : VisualElement
    {
        private readonly VisualElement _column;
        private readonly bool _columnIsLeft;
        private readonly float _minimum;
        private float _startX;
        private float _startWidth;
        private int _pointer = -1;

        /// <param name="column">The column whose width the splitter sets.</param>
        /// <param name="columnIsLeft">Whether that column is left of the splitter.</param>
        /// <param name="minimum">The smallest width of the column.</param>
        public Splitter(VisualElement column, bool columnIsLeft, float minimum)
        {
            _column = column;
            _columnIsLeft = columnIsLeft;
            _minimum = minimum;
            AddToClassList("lotfi-splitter");
            Add(new VisualElement { pickingMode = PickingMode.Ignore }.WithClass("lotfi-splitter__line"));
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
        }

        /// <summary>Raised with the column's width after a drag.</summary>
        public event Action<float> Resized;

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0)
            {
                return;
            }

            _pointer = evt.pointerId;
            _startX = evt.position.x;
            _startWidth = _column.resolvedStyle.width;
            this.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != _pointer)
            {
                return;
            }

            var delta = evt.position.x - _startX;
            var available = parent?.resolvedStyle.width ?? float.MaxValue;
            var width = Mathf.Clamp(_startWidth + (_columnIsLeft ? delta : -delta), _minimum, Math.Max(_minimum, available * 0.6f));
            _column.style.width = width;
            evt.StopPropagation();
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (evt.pointerId != _pointer)
            {
                return;
            }

            this.ReleasePointer(evt.pointerId);
            _pointer = -1;
            Resized?.Invoke(_column.resolvedStyle.width);
            evt.StopPropagation();
        }
    }

    /// <summary>Small helpers that keep the element-building code short.</summary>
    internal static class ElementExtensions
    {
        /// <summary>Adds USS classes and returns the element.</summary>
        public static T WithClass<T>(this T element, params string[] classes)
            where T : VisualElement
        {
            foreach (var name in classes)
            {
                element.AddToClassList(name);
            }

            return element;
        }

        /// <summary>Whether the element or one of its descendants has the keyboard focus.</summary>
        public static bool HasFocusWithin(this VisualElement element)
        {
            var focused = element.panel?.focusController?.focusedElement as VisualElement;
            return focused != null && (focused == element || element.Contains(focused));
        }
    }
}
