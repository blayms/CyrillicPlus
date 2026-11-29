using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Resources;
using System.Text;

namespace CyrillicPlus
{
    internal static class EmbedManager
    {
        private static Assembly _assembly;
        public static Assembly ModAssembly => _assembly ?? (_assembly = Assembly.GetExecutingAssembly());

        private static readonly Dictionary<Type, Dictionary<string, object>> _database = new Dictionary<Type, Dictionary<string, object>>();

        public static void LoadCategoryUnderType<T>(string category)
        {
            Type targetType = typeof(T);
            string[] categoryResources = ModAssembly.GetManifestResourceNames().Where((x) =>
            {
                return x.Contains($".Embeds.{category}.");
            }).ToArray();

            Dictionary<string, object> categoryDict = new Dictionary<string, object>(categoryResources.Length);

            for (int i = 0; i < categoryResources.Length; i++)
            {
                string resourceFullName = categoryResources[i];
                string cleanKey = Path.GetFileNameWithoutExtension(resourceFullName);
                byte[] resourceBytes = Extract(resourceFullName);

                if (resourceBytes == null)
                {
                    continue;
                }

                if (targetType == typeof(byte[]))
                {
                    categoryDict[cleanKey] = resourceBytes;
                }
                else if (targetType == typeof(string))
                {
                    categoryDict[cleanKey] = Encoding.UTF8.GetString(resourceBytes);
                }
            }

            _database[targetType] = categoryDict;
        }

        public static T Get<T>(string key)
        {
            Type targetType = typeof(T);
            if (!_database.TryGetValue(targetType, out Dictionary<string, object> categoryDict))
            {
                return default;
            }

            string categoryFolder = targetType == typeof(byte[]) ? "Font" : targetType.Name;
            string fullKey = $"{ModInfo.Namespace}.Embeds.{categoryFolder}.{key}";

            if (categoryDict.TryGetValue(fullKey, out object value))
            {
                return (T)value;
            }

            return default;
        }

        public static byte[] Extract(string resourceName)
        {
            ManifestResourceInfo info = ModAssembly.GetManifestResourceInfo(resourceName);
            if (info == null)
            {
                throw new MissingManifestResourceException($"Missing a referenced resource under key ({resourceName})");
            }

            if (!info.ResourceLocation.HasFlag(ResourceLocation.Embedded))
            {
                throw new MissingManifestResourceException($"An assembly resource under key ({resourceName}) exists, but it's not embedded to the dll file!");
            }

            using (Stream stream = ModAssembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    return null;
                }

                byte[] bytes = new byte[stream.Length];
                int totalRead = 0;
                while (totalRead < bytes.Length)
                {
                    int read = stream.Read(bytes, totalRead, bytes.Length - totalRead);
                    if (read == 0)
                    {
                        break;
                    }
                    totalRead += read;
                }
                return bytes;
            }
        }
    }
}