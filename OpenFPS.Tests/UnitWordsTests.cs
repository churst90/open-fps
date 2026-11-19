using OpenFPS.Common;

namespace OpenFPS.Tests;

/// <summary>The player's units in words: Cody's edge cases in both systems, the words a player types read
/// back as SI, and the settings file's word (2026-11-17: US says °F, mph, feet and miles).</summary>
public class UnitWordsTests
{
    [Theory]
    [InlineData(0.3f, UnitSystem.Metric, "0.3 metres")]
    [InlineData(0.3f, UnitSystem.US, "1 foot")]
    [InlineData(0.95f, UnitSystem.Metric, "1 metre")]
    [InlineData(0.95f, UnitSystem.US, "3 feet")]
    [InlineData(1f, UnitSystem.Metric, "1 metre")]
    [InlineData(1f, UnitSystem.US, "3 feet")]
    [InlineData(8f, UnitSystem.Metric, "8 metres")]
    [InlineData(8f, UnitSystem.US, "26 feet")]
    [InlineData(160f, UnitSystem.Metric, "160 metres")]
    [InlineData(160f, UnitSystem.US, "525 feet")]
    [InlineData(161f, UnitSystem.Metric, "161 metres")]
    [InlineData(161f, UnitSystem.US, "0.1 miles")]
    [InlineData(999f, UnitSystem.Metric, "999 metres")]
    [InlineData(999f, UnitSystem.US, "0.6 miles")]
    [InlineData(999.6f, UnitSystem.Metric, "1 kilometre")]
    [InlineData(1000f, UnitSystem.Metric, "1 kilometre")]
    [InlineData(1000f, UnitSystem.US, "0.6 miles")]
    [InlineData(1609f, UnitSystem.Metric, "1.6 kilometres")]
    [InlineData(1609f, UnitSystem.US, "1 mile")]
    public void DistancesAtTheEdges(float metres, UnitSystem units, string words)
        => Assert.Equal(words, UnitWords.Distance(metres, units));

    [Theory]
    [InlineData(5.5f, UnitSystem.Metric, 1, "5.5 metres")]
    [InlineData(1f, UnitSystem.Metric, 1, "1.0 metres")]
    [InlineData(0.04f, UnitSystem.Metric, 1, "0.0 metres")]
    [InlineData(1.2f, UnitSystem.Metric, 0, "1 metres")]
    [InlineData(25f, UnitSystem.Metric, 0, "25 metres")]
    [InlineData(999.6f, UnitSystem.Metric, 1, "1 kilometre")]
    [InlineData(5.5f, UnitSystem.US, 1, "18 feet")]
    [InlineData(30.48f, UnitSystem.US, 0, "100 feet")]
    public void ASentencesOwnPrecisionIsKeptInMetricAndReadAsUsualInUs(float metres, UnitSystem units, int decimals, string words)
        => Assert.Equal(words, UnitWords.Distance(metres, units, decimals));

    [Theory]
    [InlineData(1.2f, UnitSystem.Metric, "1 metre")]
    [InlineData(0.4f, UnitSystem.Metric, "0 metres")]
    [InlineData(1.2f, UnitSystem.US, "4 feet")]
    public void AWholeNumberSentenceMayStillSingulariseOneMetre(float metres, UnitSystem units, string words)
        => Assert.Equal(words, UnitWords.Distance(metres, units, 0, singular: true));

    [Theory]
    [InlineData(0.05f, UnitSystem.Metric, "5 centimetres")]
    [InlineData(0.05f, UnitSystem.US, "2 inches")]
    [InlineData(0.35f, UnitSystem.Metric, "35 centimetres")]
    [InlineData(0.35f, UnitSystem.US, "14 inches")]
    [InlineData(0.99f, UnitSystem.Metric, "100 centimetres")]
    [InlineData(0.99f, UnitSystem.US, "39 inches")]
    [InlineData(0.02f, UnitSystem.US, "1 inch")]
    [InlineData(0f, UnitSystem.US, "1 inch")]
    public void ShortLengthsAreCentimetresInMetricAndWholeInchesInUs(float metres, UnitSystem units, string words)
        => Assert.Equal(words, UnitWords.ShortDistance(metres, units));

    [Theory]
    [InlineData(0f, UnitSystem.Metric, "0 kilometres an hour")]
    [InlineData(0f, UnitSystem.US, "0 miles an hour")]
    [InlineData(0.44704f, UnitSystem.Metric, "2 kilometres an hour")]
    [InlineData(0.44704f, UnitSystem.US, "1 mile an hour")]
    [InlineData(13.4f, UnitSystem.Metric, "48 kilometres an hour")]
    [InlineData(13.4f, UnitSystem.US, "30 miles an hour")]
    public void SpeedsInWholeNumbers(float metresPerSecond, UnitSystem units, string words)
        => Assert.Equal(words, UnitWords.Speed(metresPerSecond, units));

    [Theory]
    [InlineData(-4f, UnitSystem.Metric, "-4 degrees Celsius")]
    [InlineData(-4f, UnitSystem.US, "25 degrees Fahrenheit")]
    [InlineData(-1f, UnitSystem.Metric, "-1 degree Celsius")]
    [InlineData(-17.5f, UnitSystem.US, "0 degrees Fahrenheit")]
    [InlineData(-18.4f, UnitSystem.US, "-1 degree Fahrenheit")]
    [InlineData(0f, UnitSystem.Metric, "0 degrees Celsius")]
    [InlineData(0f, UnitSystem.US, "32 degrees Fahrenheit")]
    [InlineData(23.9f, UnitSystem.Metric, "24 degrees Celsius")]
    [InlineData(23.9f, UnitSystem.US, "75 degrees Fahrenheit")]
    [InlineData(35f, UnitSystem.Metric, "35 degrees Celsius")]
    [InlineData(35f, UnitSystem.US, "95 degrees Fahrenheit")]
    public void TemperaturesInWholeDegrees(float celsius, UnitSystem units, string words)
        => Assert.Equal(words, UnitWords.Temperature(celsius, units));

    [Theory]
    [InlineData(UnitSystem.Metric)]
    [InlineData(UnitSystem.US)]
    public void WhatAPlayerTypesComesBackAsSi(UnitSystem units)
    {
        foreach (float typed in new[] { 0f, 1f, 12.5f, 400f })
        {
            float metres = UnitWords.DistanceToMetres(typed, units);
            float back = units == UnitSystem.US ? metres / UnitWords.MetresPerFoot : metres;
            Assert.Equal(typed, back, 3);
        }
        foreach (float typed in new[] { 0f, 1f, 20f, 70f })
        {
            float speed = UnitWords.SpeedToMetresPerSecond(typed, units);
            float back = units == UnitSystem.US ? speed / UnitWords.MetresPerSecondPerMileAnHour : speed * UnitWords.KilometresAnHourPerMetreASecond;
            Assert.Equal(typed, back, 3);
        }
        Assert.Equal(0.3048f, UnitWords.DistanceToMetres(1f, UnitSystem.US), 4);
        Assert.Equal(1609.344f, UnitWords.DistanceToMetres(5280f, UnitSystem.US), 2);
        Assert.Equal(0.44704f, UnitWords.SpeedToMetresPerSecond(1f, UnitSystem.US), 5);
        Assert.Equal(1f, UnitWords.SpeedToMetresPerSecond(3.6f, UnitSystem.Metric), 4);
    }

    [Theory]
    [InlineData(null, UnitSystem.US)]
    [InlineData("", UnitSystem.US)]
    [InlineData("US", UnitSystem.US)]
    [InlineData("us", UnitSystem.US)]
    [InlineData("imperial", UnitSystem.US)]
    [InlineData("Metric", UnitSystem.Metric)]
    [InlineData(" metric ", UnitSystem.Metric)]
    [InlineData("si", UnitSystem.Metric)]
    [InlineData("nonsense", UnitSystem.US)]
    public void TheFilesWordIsReadLenientlyAndFallsBackToUs(string? word, UnitSystem units)
        => Assert.Equal(units, UnitWords.Parse(word));
    [Theory]
    [InlineData(25f, "0.98 inches an hour")]
    [InlineData(0.5f, "0.02 inches an hour")]
    [InlineData(0.1f, "0.0039 inches an hour")]
    [InlineData(25.4f, "1 inch an hour")]
    public void ADrizzleIsNotSaidAsNoRain(float millimetresPerHour, string said)
        => Assert.Equal(said, UnitWords.RainRate(millimetresPerHour, UnitSystem.US));

    [Theory]
    [InlineData(2f, "0.08 inches")]
    [InlineData(0.1f, "0.0039 inches")]
    public void TheSmallestDropIsNotSaidAsNothing(float millimetres, string said)
        => Assert.Equal(said, UnitWords.DropSize(millimetres, UnitSystem.US));
}
