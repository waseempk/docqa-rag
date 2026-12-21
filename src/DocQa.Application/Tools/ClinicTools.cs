namespace DocQa
{
    static class ClinicTools
    {
        [System.ComponentModel.Description("Returns the opening hours of the clinic in a given city.")]
        public static string GetClinicHours(
            [System.ComponentModel.Description("City name, for example Austin")] string city)
        {
            Console.WriteLine($"[tool] GetClinicHours(city = {city})");
            return city.Equals("Austin", StringComparison.OrdinalIgnoreCase) ? "Mon-Fri 8:00-17:00"
                 : city.Equals("Dallas", StringComparison.OrdinalIgnoreCase) ? "Mon-Sat 9:00-18:00"
                 : "No clinic found in that city.";
        }

        [System.ComponentModel.Description("Returns the phone number of the clinic in a given city.")]
        public static string GetClinicPhone(
            [System.ComponentModel.Description("City name, for example Austin")] string city)
        {
            Console.WriteLine($"[tool] GetClinicPhone(city = {city})");
            return city.Equals("Austin", StringComparison.OrdinalIgnoreCase) ? "512-555-0100"
                 : city.Equals("Dallas", StringComparison.OrdinalIgnoreCase) ? "214-555-0199"
                 : "No clinic found in that city.";
        }
    }
}
