using System;
using UnityEngine.UIElements;

namespace GameLovers.UiService.Views
{
    /// <summary>
    /// Queries authored visual trees with explicit required-element contracts.
    /// </summary>
    public static class VisualElementExtensions
    {
        /// <summary>
        /// Returns the named element of the required type or reports the broken binding.
        /// </summary>
        /// <typeparam name="T">The required element type.</typeparam>
        /// <param name="root">The visual tree that owns the binding.</param>
        /// <param name="name">The authored UXML element name.</param>
        /// <returns>The matching element inside the supplied tree.</returns>
        /// <exception cref="ArgumentNullException">The root is null.</exception>
        /// <exception cref="InvalidOperationException">No element has the required name and type.</exception>
        public static T Require<T>(this VisualElement root, string name) where T : VisualElement
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            T element = root.Q<T>(name);
            if (element == null)
            {
                throw new InvalidOperationException($"UI tree '{root.name}' requires a {typeof(T).Name} named '{name}'. Check its UXML or template.");
            }

            return element;
        }
    }
}
