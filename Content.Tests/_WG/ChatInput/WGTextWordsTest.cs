using Content.Shared._WG.ChatInput;
using NUnit.Framework;

namespace Content.Tests._WG.ChatInput;

[TestFixture]
[TestOf(typeof(WGTextWords))]
public sealed class WGTextWordsTest
{
    [TestCase("hello world", 11, 6, Description = "At the end of the text, the last word goes")]
    [TestCase("hello world ", 12, 6, Description = "Trailing whitespace goes with the word before it")]
    [TestCase("hello world", 8, 6, Description = "Inside a word, the part before the caret goes")]
    [TestCase("hello", 5, 0, Description = "A single word goes entirely")]
    [TestCase("wait...", 7, 4, Description = "Punctuation is its own run")]
    [TestCase("", 0, 0, Description = "Nothing to delete")]
    [TestCase("hi there", 0, 0, Description = "Caret at the start")]
    [TestCase("line one\nline", 13, 9, Description = "A new line counts as whitespace")]
    public void PrevWordStart(string text, int caret, int expected)
    {
        Assert.That(WGTextWords.PrevWordStart(text, caret), Is.EqualTo(expected));
    }
}
