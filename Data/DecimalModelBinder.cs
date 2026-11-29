using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace SepetMarket.Data;

/// <summary>
/// Türkçe ve evrensel kültürlerde HTML5 input ve formlardan gelen
/// hem nokta '.' hem virgül ',' ile ayrılmış ondalık sayıları
/// binlik ayracı yanılgısına düşmeden hatasız ayrıştıran model binder.
/// </summary>
public class DecimalModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var valueProviderResult = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (valueProviderResult == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        var value = valueProviderResult.FirstValue;
        if (string.IsNullOrWhiteSpace(value))
        {
            return Task.CompletedTask;
        }

        // Para birimi ve sembolleri temizle
        var str = value.Trim().Replace("₺", "").Replace("TL", "").Replace("tl", "").Trim();

        // Hem nokta hem virgül varsa (örn. 1.250,50 veya 1,250.50)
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

        if (decimal.TryParse(str, NumberStyles.Any, CultureInfo.InvariantCulture, out var result))
        {
            bindingContext.Result = ModelBindingResult.Success(Math.Round(result, 3));
        }
        else
        {
            bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, "Geçerli bir sayısal değer giriniz.");
        }

        return Task.CompletedTask;
    }
}

public class DecimalModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        if (context.Metadata.ModelType == typeof(decimal) || context.Metadata.ModelType == typeof(decimal?))
        {
            return new DecimalModelBinder();
        }

        return null;
    }
}

