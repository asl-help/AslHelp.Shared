using AslHelp.Options.Reading.Checks;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AslHelp.Options.Tests;

[TestFixture]
public class CheckContextTests
{
    // A check that throws inside a buffer leaves the writer of the document in place.
    [Test]
    public void Buffer_CheckThrows_RestoresWriter()
    {
        using Utf8JsonWriter writer = new(Stream.Null);
        CheckContext context = new(writer, OptionsReaderSettings.Default, sourceCount: 1, textSources: [], places: null);

        Assert.Throws<InvalidOperationException>(() =>
        {
            using (context.Buffer())
            {
                throw new InvalidOperationException();
            }
        });
        Assert.That(context.Writer, Is.SameAs(writer));
    }

    // A value discarded inside a buffer doesn't reach the buffer. The writes after the discard still reach it.
    [Test]
    public void Buffer_DiscardInside_KeepsOnlyTheWritesOutsideTheDiscard()
    {
        using Utf8JsonWriter writer = new(Stream.Null);
        CheckContext context = new(writer, OptionsReaderSettings.Default, sourceCount: 1, textSources: [], places: null);
        byte[] buffered;

        using (var buffer = context.Buffer())
        {
            context.Writer.WriteStartArray();
            context.Writer.WriteNumberValue(1);

            using (context.Discard())
            {
                context.Writer.WriteNumberValue(2);
            }

            context.Writer.WriteNumberValue(3);
            context.Writer.WriteEndArray();
            buffered = buffer.ToArray();
        }

        Assert.That(Encoding.UTF8.GetString(buffered), Is.EqualTo("[1,3]"));
    }

    // A discard inside a discard keeps the places off until the outer one ends.
    [Test]
    public void Discard_Nested_RestoresThePlacesOnlyAtTheOuterEnd()
    {
        using Utf8JsonWriter writer = new(Stream.Null);
        Dictionary<string, Anchor> places = [];
        CheckContext context = new(writer, OptionsReaderSettings.Default, sourceCount: 1, textSources: [], places);
        Dictionary<string, Anchor>? betweenEnds;

        using (context.Discard())
        {
            using (context.Discard())
            {
            }

            betweenEnds = context.Places;
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(betweenEnds, Is.Null);
            Assert.That(context.Places, Is.SameAs(places));
            Assert.That(context.Writer, Is.SameAs(writer));
        }
    }

    // A check that throws while its output is discarded leaves the writer and the places of the document in place.
    [Test]
    public void Discard_CheckThrows_RestoresWriterAndPlaces()
    {
        using Utf8JsonWriter writer = new(Stream.Null);
        Dictionary<string, Anchor> places = [];
        CheckContext context = new(writer, OptionsReaderSettings.Default, sourceCount: 1, textSources: [], places);

        Assert.Throws<InvalidOperationException>(() =>
        {
            using (context.Discard())
            {
                throw new InvalidOperationException();
            }
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(context.Writer, Is.SameAs(writer));
            Assert.That(context.Places, Is.SameAs(places));
        }
    }
}
