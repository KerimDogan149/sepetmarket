using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SepetMarket.Data;

/// <summary>
/// JSON serileştirme ve seri durumdan çıkarmada (örneğin POS parçalı ödeme tutarları),
/// hem nokta '.' hem de virgül ',' ayraçlı sayıları, metin veya sayı biçiminde
/// kültür bağımsız olarak güvenle decimal türüne dönüştüren JSON Converter.
/// </summary>
public class FlexibleDecimalJsonConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            return Math.Round(reader.GetDecimal(), 2);
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var str = reader.GetString();
            if (string.IsNullOrWhiteSpace(str))
            {
                return 0m;
            }

            // Para birimi simgelerini, harfleri ve gereksiz boşlukları temizle
            str = str.Trim().Replace("₺", "").Replace("TL", "").Replace("tl", "").Trim();

            // Hem nokta hem virgül içeriyorsa (örn: 1.250,50 veya 1,250.50)
            if (str.Contains('.') && str.Contains(','))
            {
                if (str.IndexOf('.') < str.IndexOf(','))
                {
                    // 1.250,50 -> noktayı kaldır, virgülü noktaya çevir
                    str = str.Replace(".", "").Replace(',', '.');
                }
                else
                {
                    // 1,250.50 -> virgülü kaldır
                    str = str.Replace(",", "");
                }
            }
            else if (str.Contains(','))
            {
                // 150,50 -> 150.50
                str = str.Replace(',', '.');
            }

            if (decimal.TryParse(str, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            {
                return Math.Round(parsed, 2);
            }
        }

        return 0m;
    }

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(Math.Round(value, 2));
    }
}

/// <summary>
/// Nullable decimal (decimal?) için esnek JSON converter.
/// </summary>
public class FlexibleNullableDecimalJsonConverter : JsonConverter<decimal?>
{
    private static readonly FlexibleDecimalJsonConverter _inner = new();

    public override decimal? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        return _inner.Read(ref reader, typeof(decimal), options);
    }

    public override void Write(Utf8JsonWriter writer, decimal? value, JsonSerializerOptions options)
    {
        if (value.HasValue)
        {
            writer.WriteNumberValue(Math.Round(value.Value, 2));
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}

