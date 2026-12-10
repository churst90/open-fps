namespace OpenFPS.Graphics;

/// <summary>
/// Who a person is, drawn from the US adult population by their id (stage 7): sex and age by the Census Bureau's
/// counts, height, body-mass index, waist and upper arm by the CDC's measured percentiles for that sex and age. The
/// same id is always the same person, on every client, with nothing sent.
/// </summary>
public static class Population
{
    /// <summary>A person's sex, age in years, height in metres, mass in kilograms, and waist and upper-arm girths in metres.</summary>
    public readonly record struct Person(bool Male, float Years, float Metres, float Kilograms, float Waist, float Arm)
    {
        public float BodyMassIndex => Kilograms / (Metres * Metres);
    }

    /// <summary>The age bands the tables are kept in, from their lower age; the last runs to <see cref="Oldest"/>.</summary>
    public static readonly int[] Bands = { 20, 30, 40, 50, 60, 70, 80 };

    /// <summary>The oldest age drawn: the 80-and-over band is spread to here.</summary>
    public const int Oldest = 90;

    /// <summary>The percentiles the CDC tables give.</summary>
    public static readonly float[] Percentiles = { 0.05f, 0.10f, 0.15f, 0.25f, 0.50f, 0.75f, 0.85f, 0.90f, 0.95f };

    // US resident population by age band, women then men: Census Bureau, Vintage 2023 estimates for 1 July 2023
    // (nc-est2023-agesex-res.csv, POPESTIMATE2023), summed over single years.
    private static readonly double[] Women = { 21_526_823, 22_783_431, 20_816_548, 20_815_883, 20_936_168, 14_546_130, 7_895_223 };
    private static readonly double[] Men = { 22_302_709, 23_247_369, 20_884_511, 20_467_145, 19_462_714, 12_375_843, 5_280_437 };

    // Standing height, cm, and body-mass index, kg/m², at the percentiles above, by age band: Fryar et al.,
    // "Anthropometric reference data for children and adults: United States, 2015-2018", NCHS Vital Health Stat 3(46),
    // 2021, tables 9 and 11 (height) and 14 and 15 (BMI), all race and Hispanic-origin groups.
    private static readonly float[][] WomenHeight =
    {
        new[] { 151.0f, 153.8f, 155.3f, 158.1f, 162.8f, 167.0f, 169.5f, 170.8f, 172.8f },
        new[] { 151.2f, 154.1f, 155.5f, 157.9f, 162.6f, 167.7f, 170.1f, 171.3f, 173.4f },
        new[] { 150.7f, 152.9f, 154.6f, 157.7f, 162.6f, 166.6f, 169.4f, 171.4f, 174.2f },
        new[] { 150.7f, 152.9f, 154.2f, 156.5f, 160.9f, 165.9f, 168.8f, 170.1f, 171.4f },
        new[] { 149.3f, 152.7f, 153.8f, 155.9f, 160.8f, 165.3f, 167.6f, 168.9f, 171.7f },
        new[] { 147.5f, 150.6f, 152.3f, 153.9f, 157.9f, 162.6f, 164.8f, 165.9f, 168.1f },
        new[] { 145.3f, 147.1f, 149.3f, 151.5f, 155.8f, 159.7f, 161.8f, 163.5f, 166.7f },
    };
    private static readonly float[][] MenHeight =
    {
        new[] { 164.5f, 167.1f, 168.3f, 171.0f, 176.0f, 180.2f, 183.1f, 184.9f, 187.1f },
        new[] { 163.5f, 166.6f, 168.7f, 171.2f, 176.7f, 181.4f, 184.5f, 186.3f, 188.7f },
        new[] { 163.6f, 166.2f, 168.3f, 171.5f, 176.5f, 181.4f, 183.0f, 184.9f, 188.4f },
        new[] { 162.8f, 165.2f, 167.6f, 170.1f, 175.3f, 180.6f, 183.1f, 184.9f, 187.7f },
        new[] { 162.5f, 165.0f, 166.9f, 169.4f, 174.3f, 178.8f, 182.1f, 183.7f, 185.0f },
        new[] { 161.5f, 164.6f, 166.2f, 168.6f, 173.1f, 177.5f, 179.3f, 182.5f, 184.7f },
        new[] { 157.4f, 161.0f, 163.0f, 166.0f, 170.3f, 175.3f, 178.2f, 179.6f, 182.3f },
    };
    private static readonly float[][] WomenBmi =
    {
        new[] { 18.6f, 19.6f, 20.4f, 21.9f, 26.2f, 32.9f, 37.4f, 39.6f, 43.3f },
        new[] { 19.8f, 21.2f, 22.0f, 23.6f, 28.3f, 34.2f, 38.2f, 41.1f, 46.1f },
        new[] { 20.6f, 22.0f, 22.8f, 24.4f, 28.6f, 34.8f, 39.3f, 43.1f, 46.6f },
        new[] { 19.6f, 21.5f, 22.5f, 24.3f, 29.1f, 34.2f, 37.7f, 41.5f, 45.7f },
        new[] { 20.4f, 22.2f, 23.2f, 24.9f, 29.2f, 34.7f, 37.2f, 39.5f, 42.9f },
        new[] { 20.8f, 22.0f, 23.3f, 25.3f, 28.8f, 33.3f, 35.7f, 37.9f, 42.1f },
        new[] { 19.9f, 20.8f, 22.2f, 23.8f, 27.5f, 30.8f, 33.5f, 35.5f, 39.3f },
    };
    private static readonly float[][] MenBmi =
    {
        new[] { 18.7f, 20.0f, 21.0f, 22.6f, 26.5f, 31.6f, 34.4f, 36.8f, 39.5f },
        new[] { 21.6f, 23.0f, 23.8f, 25.4f, 28.9f, 33.7f, 36.4f, 38.3f, 43.4f },
        new[] { 22.1f, 23.5f, 24.7f, 26.2f, 29.1f, 32.8f, 35.5f, 38.1f, 41.8f },
        new[] { 21.8f, 22.6f, 24.0f, 25.2f, 29.1f, 32.8f, 35.5f, 37.4f, 41.7f },
        new[] { 22.2f, 23.2f, 23.9f, 25.8f, 28.9f, 33.3f, 35.3f, 37.1f, 40.3f },
        new[] { 20.9f, 22.9f, 24.1f, 25.9f, 28.2f, 32.8f, 34.5f, 35.6f, 37.2f },
        new[] { 21.1f, 22.3f, 22.9f, 24.3f, 27.2f, 30.2f, 32.3f, 34.0f, 35.5f },
    };

    // Waist circumference, cm, taped at the top of the hip bone, and mid-upper arm circumference, cm, at the same
    // percentiles and bands: the same report, tables 19 and 20 (waist) and 22 and 23 (arm).
    private static readonly float[][] WomenWaist =
    {
        new[] { 69.6f, 71.7f, 73.6f, 77.5f, 88.9f, 103.8f, 113.1f, 118.8f, 125.5f },
        new[] { 72.7f, 75.5f, 78.5f, 83.3f, 94.2f, 107.1f, 117.1f, 121.2f, 133.6f },
        new[] { 77.2f, 79.9f, 82.2f, 85.9f, 96.1f, 109.1f, 119.7f, 124.0f, 133.1f },
        new[] { 74.2f, 78.6f, 82.4f, 87.1f, 97.9f, 110.5f, 117.1f, 122.5f, 128.6f },
        new[] { 77.9f, 81.5f, 85.2f, 89.9f, 100.2f, 113.1f, 119.4f, 122.8f, 130.8f },
        new[] { 79.2f, 83.0f, 86.5f, 91.8f, 100.7f, 110.2f, 115.7f, 118.7f, 124.5f },
        new[] { 76.4f, 79.5f, 83.1f, 89.0f, 98.4f, 107.2f, 111.6f, 115.8f, 118.8f },
    };
    private static readonly float[][] MenWaist =
    {
        new[] { 72.4f, 75.6f, 77.0f, 81.0f, 90.7f, 105.3f, 111.2f, 117.4f, 127.3f },
        new[] { 80.5f, 84.3f, 86.6f, 90.7f, 99.9f, 111.2f, 120.5f, 125.2f, 132.7f },
        new[] { 81.3f, 86.2f, 89.8f, 94.4f, 102.8f, 111.9f, 118.0f, 123.5f, 134.1f },
        new[] { 83.8f, 87.9f, 90.6f, 94.7f, 103.3f, 113.0f, 119.4f, 126.5f, 135.1f },
        new[] { 82.8f, 89.4f, 92.1f, 96.4f, 106.2f, 115.9f, 121.9f, 127.7f, 136.3f },
        new[] { 85.7f, 89.9f, 92.6f, 98.9f, 106.6f, 115.8f, 120.5f, 124.6f, 131.1f },
        new[] { 83.7f, 89.2f, 92.2f, 95.7f, 104.1f, 112.3f, 116.6f, 119.9f, 126.7f },
    };
    private static readonly float[][] WomenArm =
    {
        new[] { 23.7f, 24.9f, 25.5f, 26.8f, 30.6f, 35.2f, 38.3f, 40.2f, 42.0f },
        new[] { 25.1f, 26.4f, 27.0f, 28.5f, 32.0f, 36.0f, 38.2f, 40.8f, 43.1f },
        new[] { 25.7f, 26.8f, 27.8f, 29.1f, 32.3f, 36.5f, 39.3f, 41.6f, 43.5f },
        new[] { 25.1f, 26.1f, 27.5f, 28.9f, 32.1f, 35.7f, 38.1f, 39.7f, 43.3f },
        new[] { 25.0f, 26.5f, 27.3f, 28.9f, 31.7f, 35.4f, 37.4f, 39.2f, 41.0f },
        new[] { 24.9f, 26.2f, 27.0f, 28.4f, 31.2f, 34.6f, 36.7f, 38.0f, 41.3f },
        new[] { 23.0f, 23.6f, 24.8f, 26.5f, 29.1f, 32.5f, 33.7f, 34.7f, 37.4f },
    };
    private static readonly float[][] MenArm =
    {
        new[] { 26.2f, 28.0f, 28.9f, 30.1f, 34.0f, 37.0f, 39.5f, 41.1f, 43.0f },
        new[] { 29.2f, 30.3f, 31.0f, 32.5f, 35.2f, 38.4f, 40.1f, 42.0f, 45.2f },
        new[] { 29.2f, 30.7f, 31.5f, 32.9f, 35.0f, 38.1f, 40.0f, 41.4f, 43.2f },
        new[] { 28.0f, 29.4f, 30.2f, 31.5f, 34.4f, 37.5f, 39.6f, 40.0f, 42.6f },
        new[] { 27.6f, 29.3f, 29.9f, 31.2f, 34.0f, 37.0f, 38.7f, 39.7f, 42.0f },
        new[] { 26.7f, 27.9f, 28.9f, 30.3f, 33.0f, 36.2f, 37.6f, 38.7f, 39.6f },
        new[] { 25.4f, 26.2f, 27.2f, 28.3f, 30.5f, 33.3f, 34.7f, 35.4f, 36.9f },
    };

    /// <summary>
    /// The person <paramref name="id"/> is. Height and BMI are drawn apart, as BMI was made to be: it is the
    /// measure of weight that height does not predict. Past the tables' 5th and 95th percentiles a draw follows the
    /// slope of the last step out, to the 1st and 99th, and no further. Waist and arm are drawn at the BMI's own
    /// percentile: the report gives each alone, and they rise with BMI closely enough (r near 0.9 for the waist) that
    /// the same rank in each is the nearer guess than ranks drawn apart, which would give thin people heavy waists.
    /// </summary>
    public static Person Of(int id)
    {
        double sex = Fraction(id, 0), age = Fraction(id, 1);
        double women = Women.Sum(), men = Men.Sum();
        bool male = sex * (women + men) >= women;
        var counts = male ? Men : Women;
        double at = age * counts.Sum();
        int band = 0;
        while (band < counts.Length - 1 && at >= counts[band]) at -= counts[band++];
        int top = band + 1 < Bands.Length ? Bands[band + 1] : Oldest;
        float years = Bands[band] + (float)(at / counts[band]) * (top - Bands[band]);
        float metres = At((male ? MenHeight : WomenHeight)[band], (float)Fraction(id, 2)) / 100f;
        float rank = (float)Fraction(id, 3);
        float bmi = BmiAt(male, band, rank);
        return new Person(male, years, metres, bmi * metres * metres, WaistAt(male, band, rank), ArmAt(male, band, rank));
    }

    /// <summary>The BMI, waist (m) and upper arm (m) at rank <paramref name="u"/> in an age band.</summary>
    public static float BmiAt(bool male, int band, float u) => At((male ? MenBmi : WomenBmi)[band], u);
    public static float WaistAt(bool male, int band, float u) => At((male ? MenWaist : WomenWaist)[band], u) / 100f;
    public static float ArmAt(bool male, int band, float u) => At((male ? MenArm : WomenArm)[band], u) / 100f;

    /// <summary>
    /// The girths, m, that ANSUR II measured on people of this one's sex, height and BMI, and the depth of their waist:
    /// least squares over the US Army's 2012 survey (4,082 men, 1,986 women), each girth as a + b √BMI · stature +
    /// c · stature, since a girth at a share of height grows as the root of the cross-section it closes round, with
    /// no bend left across BMI bands. The depth is from the person's waist, the same survey's 0.30 of it less 4 cm
    /// (R² 0.92 men, 0.87 women). Soldiers carry more muscle at a BMI than others do; the waist and upper arm, where
    /// fat shows most, are each person's own from NHANES.
    /// </summary>
    public static (float Chest, float Buttocks, float Thigh, float Calf, float Neck, float WaistDepth) Girths(Person p)
    {
        float root = MathF.Sqrt(p.BodyMassIndex) * p.Metres;
        float Law(float a, float b, float c) => a + b * root + c * p.Metres;
        return p.Male
            ? (Law(0.5021f, 0.1167f, -0.2955f), Law(0.3503f, 0.1000f, -0.1439f), Law(0.2412f, 0.0773f, -0.1869f),
               Law(0.1891f, 0.0353f, -0.0698f), Law(0.2682f, 0.0305f, -0.0861f), -0.0419f + 0.2974f * p.Waist)
            : (Law(0.4986f, 0.1215f, -0.3367f), Law(0.3829f, 0.1149f, -0.1868f), Law(0.2363f, 0.0861f, -0.2006f),
               Law(0.1550f, 0.0373f, -0.0542f), Law(0.2057f, 0.0247f, -0.0483f), -0.0384f + 0.2921f * p.Waist);
    }

    /// <summary>The value at fraction <paramref name="u"/> of a table at <see cref="Percentiles"/>, straight between.</summary>
    public static float At(float[] table, float u)
    {
        var p = Percentiles;
        u = Math.Clamp(u, 0.01f, 0.99f);
        int i = 0;
        while (i < p.Length - 2 && u > p[i + 1]) i++;
        return table[i] + (u - p[i]) / (p[i + 1] - p[i]) * (table[i + 1] - table[i]);
    }

    // An id spread over [0, 1) for each of a person's draws, by SplitMix64's finaliser, as Paints spreads its own.
    private static double Fraction(int id, int draw)
    {
        ulong z = ((ulong)(uint)id << 8 | (uint)draw) * 0x9E3779B97F4A7C15UL + 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 11) / (double)(1UL << 53);
    }
}
