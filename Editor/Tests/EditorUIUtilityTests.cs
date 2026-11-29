using System.Collections.Generic;
using NUnit.Framework;

namespace Kanameliser.ColorVariantGenerator.Tests
{
    public class EditorUIUtilityTests
    {
        [Test]
        public void CreateIntPopupField_SelectsByValueNotIndex()
        {
            // Choices start with -1 ("unmatched" / "keep base"), so values and indices differ
            var choices = new List<int> { -1, 0, 1, 2 };

            var field = EditorUIUtility.CreateIntPopupField(choices, 0, i => i.ToString(), i => i.ToString());

            Assert.That(field.value, Is.EqualTo(0));
        }

        [Test]
        public void CreateIntPopupField_SelectsNegativeValue()
        {
            var choices = new List<int> { -1, 0, 1 };

            var field = EditorUIUtility.CreateIntPopupField(choices, -1, i => i.ToString(), i => i.ToString());

            Assert.That(field.value, Is.EqualTo(-1));
        }

        [Test]
        public void CreateIntPopupField_UnknownValueFallsBackToFirstChoice()
        {
            var choices = new List<int> { -1, 0, 1 };

            var field = EditorUIUtility.CreateIntPopupField(choices, 5, i => i.ToString(), i => i.ToString());

            Assert.That(field.value, Is.EqualTo(-1));
        }

        [Test]
        public void ToMenuItemText_ReplacesSlashes()
        {
            Assert.That(EditorUIUtility.ToMenuItemText("Jacket/Mesh/0"), Does.Not.Contain("/"));
        }
    }
}
