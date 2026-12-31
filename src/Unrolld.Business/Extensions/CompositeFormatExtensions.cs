using System.Globalization;
using System.Text;

namespace Unrolld.Business.Extensions;

internal static class CompositeFormatExtensions
{
    extension(CompositeFormat format)
    {
        public string Format(params object?[] args) =>
            string.Format(CultureInfo.CurrentCulture, format, args);
    }
}
