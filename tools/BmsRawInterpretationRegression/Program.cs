using LubaLinkInspector.Services;
using System.Globalization;

static void Require(bool ok, string description)
{
    if (!ok) throw new Exception("BMS raw regression failed: " + description);
}

var charge = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
{
    ["status_info"]="6146", ["bms_flags"]="640", ["charge_state"]="2",
    ["afe_voltage"]="22.50", ["afe_current"]="65.70",
    ["maxChargeCurrent"]="0.83", ["maxDisChargeCurrent"]="3.88",
    ["charge_voltage"]="0.00", ["charge_plug_flag"]="0",
    ["design_cap"]="6833", ["capacity"]="2117",
    ["protect_info"]="0", ["self_check"]="0"
};
var meter = new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase)
{
    ["voltage"]=22.50, ["current"]=6.51, ["level"]=27
};
var output = BmsRawInterpretation.Describe(charge,meter,"BW 6S4P · v2.21");
Require(output.Contains("0x1802") && output.Contains("1, 11, 12"), "status bit mapping");
Require(output.Contains("0x0280") && output.Contains("7, 9"), "bms flag bit mapping");
Require(output.Contains("6.57") && output.Contains("6.51") && output.Contains("0.06"), "AFE tentative factor");
Require(output.Contains("charge_plug_flag=0"), "charge plug contradictory field");
Require(output.Contains("НЕ является SOH", StringComparison.OrdinalIgnoreCase), "remaining capacity must not be misrepresented");
Require(output.Contains("без масштаба") || output.Contains("непосредственно"), "max charge remains raw");
Require(output.Contains("НЕ заводской enum"), "observed mapping explicitly provisional");
Require(!output.Contains("КОРРЕЛЯЦИЯ · status_info: ранее наблюдался при отрицательном"), "wrong state");

var discharge = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)
{
    ["status_info"]="6148", ["afe_current"]="-27.50",
    ["capacity"]="6152", ["design_cap"]="7322",
    ["discharge_time"]="135", ["need_charge_time"]="65535",
    ["bms_flags"]="385",
    ["protect_info"]="0",["self_check"]="0"
};
var load = new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase)
{
    ["voltage"]=23, ["current"]=-2.86, ["level"]=85
};
var d = BmsRawInterpretation.Describe(discharge,load,"BW 6S4P · v2.21");
Require(d.Contains("0x1804") && d.Contains("2, 11, 12"), "discharge status bits");
Require(d.Contains("-2.75") && d.Contains("-2.86"), "signed AFE sample");
Require(d.Contains("discharge_time=135") && d.Contains("129 мин"), "probable minutes-to-empty");
Require(d.Contains("need_charge_time=65535"), "sentinel recognized");

var pause = new Dictionary<string,string> { ["status_info"]="4097",["bms_flags"]="512" };
var idle = new Dictionary<string,double> { ["current"]=0 };
var i = BmsRawInterpretation.Describe(pause,idle,"BW 6S4P · v2.21");
Require(i.Contains("0x1001") && i.Contains("0, 12"), "idle bits");
Require(i.Contains("0x0200") && i.Contains("9"), "idle flag bits");

var otherProfile = BmsRawInterpretation.Describe(charge,meter,"unknown");
Require(!otherProfile.Contains("НЕ заводской enum"), "do not apply BW 6S4P empirical mapping to other BMS families");

var noData = BmsRawInterpretation.Describe(new Dictionary<string,string>(),new Dictionary<string,double>(),null);
Require(noData.Contains("нет данных", StringComparison.OrdinalIgnoreCase) ||
        noData.Contains("НЕТ ДАННЫХ"), "missing FET must not report OFF");
Require(!noData.Contains("0x1802"), "absent status must not be fabricated");

Console.WriteLine("PASS: original photo + historic 6S4P BMS sample interpretation, signed AFE, raw FET, profile gate, unknown state.");
