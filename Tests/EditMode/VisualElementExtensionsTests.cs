using System;
using GameLovers.UiService.Views;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace GameLovers.UiService.Tests
{
    public sealed class VisualElementExtensionsTests
    {
        [Test]
        // ADMIT: VisualElementExtensions.Require must resolve within the supplied subtree rather than crossing into another component's named binding.
        // A2: Runtime/Views/VisualElementExtensions.cs VisualElementExtensions.Require — query root.parent instead of root.
        public void Require_RepeatedNamesInSiblingTrees_UsesTheSuppliedRoot()
        {
            var document = new VisualElement();
            var first = new VisualElement();
            var second = new VisualElement();
            var expected = new Button { name = "accept" };
            first.Add(new Button { name = "accept" });
            second.Add(expected);
            document.Add(first);
            document.Add(second);

            Assert.That(second.Require<Button>("accept"), Is.SameAs(expected));
        }

        [TestCase(false)]
        [TestCase(true)]
        // ADMIT: VisualElementExtensions.Require must report a missing or mistyped required binding at lookup time.
        // A2: Runtime/Views/VisualElementExtensions.cs VisualElementExtensions.Require — return null instead of throwing InvalidOperationException.
        public void Require_MissingOrWrongType_IdentifiesNameTypeAndTree(bool wrongType)
        {
            var root = new VisualElement { name = "popup" };
            if (wrongType)
            {
                root.Add(new Label { name = "accept" });
            }

            var error = Assert.Throws<InvalidOperationException>(() => root.Require<Button>("accept"));
            Assert.That(error.Message, Does.Contain("accept").And.Contain("Button").And.Contain("popup"));
        }
    }
}
