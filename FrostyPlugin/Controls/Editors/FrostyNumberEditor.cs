using Frosty.Controls;
using Frosty.Hash;
using System;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Frosty.Core.Controls.Editors
{
    class FrostyNumberEditor : FrostyTypeEditor<FrostyEllipsedTextBox>
    {
        private class NumberToStringConverter : IValueConverter
        {
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                return value.ToString();
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                FrostyPropertyGridItemData item = (FrostyPropertyGridItemData)parameter;
                Type valueType = item.Value.GetType();

                string strValue = (string)value;
                if (strValue == "" || strValue == null)
                    strValue = "0";

                if (valueType == typeof(sbyte)) return ParseNumber(valueType, strValue);
                else if (valueType == typeof(byte)) return ParseNumber(valueType, strValue);
                else if (valueType == typeof(short)) return ParseNumber(valueType, strValue);
                else if (valueType == typeof(ushort)) return ParseNumber(valueType, strValue);
                else if (valueType == typeof(int))
                {
                    int tmpValue = 0;
                    if (strValue != "")
                    {
                        if (!int.TryParse(strValue, out tmpValue))
                        {
                            tmpValue = ConvertOrHashInt(strValue);
                        }
                    }
                    return tmpValue;
                }
                else if (valueType == typeof(uint))
                {
                    uint tmpValue = 0;
                    if (strValue != "")
                    {
                        if (!uint.TryParse(strValue, out tmpValue))
                        {
                            tmpValue = (uint)ConvertOrHashInt(strValue);
                        }
                    }
                    return tmpValue;
                }
                else if (valueType == typeof(long)) return ParseNumber(valueType, strValue);
                else if (valueType == typeof(ulong)) return ParseNumber(valueType, strValue);
                else if (valueType == typeof(float)) return ParseNumber(valueType, strValue);
                else if (valueType == typeof(double)) return ParseNumber(valueType, strValue);

                return 0;
            }

            private int ConvertOrHashInt(string value)
            {
                if (value.StartsWith("0x"))
                {
                    value = value.Remove(0, 2);
                    return int.Parse(value, NumberStyles.HexNumber);
                }
                else if (TrySolve(value, out double result) && result >= int.MinValue && result <= uint.MaxValue)
                {
                    return unchecked((int)(long)result);
                }
                else
                {
                    value = value.Trim('\"');
                    return Fnv1.HashString(value);
                }
            }
        }
        private class NumberValidationRule : ValidationRule
        {
            private Type type;
            public NumberValidationRule(Type inType)
            {
                type = inType;
            }

            public override ValidationResult Validate(object value, CultureInfo cultureInfo)
            {
                try
                {
                    string strValue = (string)value;
                    if (strValue == "" || strValue == null)
                        return new ValidationResult(true, null);

                    if (type == typeof(sbyte)) ParseNumber(type, strValue);
                    else if (type == typeof(byte)) ParseNumber(type, strValue);
                    else if (type == typeof(short)) ParseNumber(type, strValue);
                    else if (type == typeof(ushort)) ParseNumber(type, strValue);
                    else if (type == typeof(int))
                    {
                        try { int.Parse(strValue); }
                        catch (OverflowException) { return new ValidationResult(false, null); }
                        catch (Exception) { }
                        return new ValidationResult(true, null);
                    }
                    else if (type == typeof(uint))
                    {
                        try { uint.Parse(strValue); }
                        catch (OverflowException) { return new ValidationResult(false, null); }
                        catch (Exception) { }
                        return new ValidationResult(true, null);
                    }
                    else if (type == typeof(long)) ParseNumber(type, strValue);
                    else if (type == typeof(ulong)) ParseNumber(type, strValue);
                    else if (type == typeof(float)) ParseNumber(type, strValue);
                    else if (type == typeof(double)) ParseNumber(type, strValue);
                }
                catch (Exception)
                {
                    return new ValidationResult(false, null);
                }
                return new ValidationResult(true, null);
            }
        }

        public FrostyNumberEditor()
        {
            ValueProperty = TextBox.TextProperty;
            ValueConverter = new NumberToStringConverter();
        }

        protected override void CustomizeEditor(FrostyEllipsedTextBox editor, FrostyPropertyGridItemData item)
        {
            base.CustomizeEditor(editor, item);
            ValidationRule = new NumberValidationRule(item.Value.GetType());

            editor.Padding = new Thickness(0);
            editor.Background = new SolidColorBrush(new Color() { A = 0, R = 0, G = 0, B = 0 });
            editor.Height = 22;
            editor.VerticalContentAlignment = VerticalAlignment.Center;
            editor.Margin = new Thickness(-2, 0, 0, 0);
            editor.GotKeyboardFocus += (s, o) => { editor.SelectAll(); };
            editor.AcceptsReturn = false;
        }

        // [Editor fix] a box that does not hold a plain number can hold a sum such as 2*3+1, as in Frosty 1.0.6.3
        private static bool TrySolve(string expression, out double result)
        {
            result = 0;
            try
            {
                object value = new DataTable().Compute(expression, null);
                if (value is bool || value is string)
                    return false;
                result = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                return !double.IsNaN(result) && !double.IsInfinity(result);
            }
            catch
            {
                return false;
            }
        }

        private static object ParseNumber(Type type, string text)
        {
            try
            {
                return Convert.ChangeType(text, type);
            }
            catch (FormatException)
            {
                if (!TrySolve(text, out double result))
                    throw;
                bool whole = type != typeof(float) && type != typeof(double);
                return Convert.ChangeType(whole ? Math.Truncate(result) : result, type);
            }
        }
    }
}
