using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace CargoDistrict.Sim
{
    /// <summary>
    /// JSON biçimi TS sürümüyle aynı: alan adları camelCase, JsMap nesne olarak (anahtar sırası korunur), tür dizileri sayı dizisi.
    /// Kayıt dosyaları web ve Unity sürümleri arasında taşınabilir.
    /// </summary>
    public static class SimJson
    {
        public static readonly JsonSerializerSettings Settings = Make();
        static JsonSerializerSettings Make()
        {
            var s = new JsonSerializerSettings
            {
                ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false, OverrideSpecifiedNames = false } },
                NullValueHandling = NullValueHandling.Include,
                FloatFormatHandling = FloatFormatHandling.Symbol,
            };
            s.Converters.Add(new JsNumberConverter());
            s.Converters.Add(new JsMapConverter());
            s.Converters.Add(new ByteArrayConverter());
            return s;
        }
        public static JsonSerializer Serializer => JsonSerializer.Create(Settings);
        public static string Serialize(object o) => JsonConvert.SerializeObject(o, Settings);
        public static T Deserialize<T>(string s) => JsonConvert.DeserializeObject<T>(s, Settings);
        /// <summary>Gerçek JSON metni üzerinden (JsNumberConverter ham sayı yazdığı için JToken.FromObject kullanılmaz).</summary>
        public static JToken ToToken(object o) => JToken.Parse(Serialize(o));
    }

    /// <summary>
    /// Sayılar JSON.stringify gibi yazılır: tam sayılar ".0" olmadan, NaN/±Infinity null, üs biçimi "1e+21"/"1e-7".
    /// null bir double alana +Infinity olarak okunur (TS yalnız Infinity/NaN için null yazar; double? alanlarda null kalır).
    /// </summary>
    public class JsNumberConverter : JsonConverter
    {
        public override bool CanConvert(Type t) => t == typeof(double) || t == typeof(double?);
        public override void WriteJson(JsonWriter w, object value, JsonSerializer ser)
        {
            if (value == null) { w.WriteNull(); return; }
            var d = (double)value;
            if (double.IsNaN(d) || double.IsInfinity(d)) w.WriteNull(); else w.WriteRawValue(Js.NumberToString(d));
        }
        public override object ReadJson(JsonReader r, Type t, object existing, JsonSerializer ser)
        {
            if (r.TokenType == JsonToken.Null) return t == typeof(double?) ? (object)null : double.PositiveInfinity; // TS Infinity → JSON null (iç sözleşmelerde expiresAt)
            if (r.TokenType == JsonToken.Integer || r.TokenType == JsonToken.Float) return Convert.ToDouble(r.Value, System.Globalization.CultureInfo.InvariantCulture);
            if (r.TokenType == JsonToken.Boolean) return (bool)r.Value ? 1.0 : 0.0;
            if (r.TokenType == JsonToken.String) return double.TryParse((string)r.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
            throw new JsonSerializationException("number expected");
        }
    }

    /// <summary>JsMap&lt;T&gt; ↔ JSON nesnesi. Msg parametrelerindeki iç içe Msg nesneleri { k, p } olarak okunur.</summary>
    public class JsMapConverter : JsonConverter
    {
        public override bool CanConvert(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(JsMap<>);
        public override void WriteJson(JsonWriter w, object value, JsonSerializer ser)
        {
            w.WriteStartObject();
            foreach (var kv in (System.Collections.IEnumerable)value)
            {
                var t = kv.GetType();
                w.WritePropertyName((string)t.GetProperty("Key").GetValue(kv));
                ser.Serialize(w, t.GetProperty("Value").GetValue(kv));
            }
            w.WriteEndObject();
        }
        public override object ReadJson(JsonReader r, Type t, object existing, JsonSerializer ser)
        {
            if (r.TokenType == JsonToken.Null) return null;
            var vt = t.GetGenericArguments()[0];
            var map = Activator.CreateInstance(t);
            var set = t.GetMethod("Set");
            var obj = JObject.Load(r);
            foreach (var p in obj.Properties())
            {
                object v;
                if (vt == typeof(object)) v = p.Value.Type == JTokenType.Object ? p.Value.ToObject<Msg>(ser) : p.Value.Type == JTokenType.String ? (object)(string)p.Value : (double)p.Value;
                else v = p.Value.ToObject(vt, ser);
                set.Invoke(map, new[] { p.Name, v });
            }
            return map;
        }
    }

    public class ByteArrayConverter : JsonConverter
    {
        public override bool CanConvert(Type t) => t == typeof(byte[]) || t == typeof(short[]);
        public override void WriteJson(JsonWriter w, object value, JsonSerializer ser)
        {
            w.WriteStartArray();
            if (value is byte[] b) foreach (var x in b) w.WriteValue(x); else foreach (var x in (short[])value) w.WriteValue(x);
            w.WriteEndArray();
        }
        public override object ReadJson(JsonReader r, Type t, object existing, JsonSerializer ser)
        {
            var a = JArray.Load(r);
            if (t == typeof(byte[])) { var o = new byte[a.Count]; for (var i = 0; i < o.Length; i++) o[i] = (byte)(int)a[i]; return o; }
            var s = new short[a.Count]; for (var i = 0; i < s.Length; i++) s[i] = (short)(int)a[i]; return s;
        }
    }
}
