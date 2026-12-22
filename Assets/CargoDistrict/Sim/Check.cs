namespace CargoDistrict.Sim
{
    /// <summary>TS'deki { ok, reason?, ... } dönüşleri. Ek alanlar (amount, id) isteğe bağlı.</summary>
    public class Check
    {
        public bool Ok; public Msg Reason; public double? Amount, Bonus; public string Id;
        public static Check Yes() => new Check { Ok = true };
        public static Check No(Msg reason) => new Check { Ok = false, Reason = reason };
        public static Check No(string key) => new Check { Ok = false, Reason = Msg.Of(key) };
    }
}
