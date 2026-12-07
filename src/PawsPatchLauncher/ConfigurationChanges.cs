namespace PawsPatchLauncher;

public sealed record ConfigurationChange(string Name,string Before,string After);
public static class ConfigurationChanges
{
 public static string LocalizeName(string english,string language)
 {
  var option=GameplayOptions.LocalizeName(english,language);
  if(option!=english)return option;
  foreach(var (ru,en) in new[]{("Канал","Channel"),("Мод","Mod"),("Только файловые изменения","File changes only"),("Язык текста","Text language"),("Язык озвучки","Speech language")})
   if(en==english)return UiLanguages.Text(language,ru,en);
  foreach(var group in CustomVoices.Groups)
   if(english=="Speech language · "+CustomVoices.Label(group,"en"))
    return UiLanguages.Text(language,"Язык озвучки","Speech language")+" · "+CustomVoices.Label(group,language);
  return UiLanguages.English(language,english);
 }
 public static string LocalizeValue(string english,string language)
 {
  if(english is "On" or "Off")return UiLanguages.Text(language,english=="On"?"Вкл.":"Выкл.",english);
  if(english is "Beta" or "Release")return ChannelPresentation.Name(english=="Beta"?"beta":"stable",language);
  foreach(var code in GameLanguages.Choices.Concat(new[]{"custom"}))
   if(UiLanguages.GameLanguageName(code,"en")==english)return UiLanguages.GameLanguageName(code,language);
  return UiLanguages.English(language,english);
 }
 public static IReadOnlyList<ConfigurationChange> Compare(UserSettings before,UserSettings after,string language)
 {
  if (PawComponentPolicy.Enabled) return CompareCurrent(before,after,language);
  return Compare(before,after,language=="ru").Select(c=>new ConfigurationChange(
   UiLanguages.English(language,c.Name),UiLanguages.English(language,c.Before),UiLanguages.English(language,c.After))).ToArray();
 }
 public static IReadOnlyList<string> Describe(UserSettings before,UserSettings after,string language)
 {
  var changes=Compare(before,after,language);
  return changes.Count==0?[UiLanguages.Text(language,"Конфигурации совпадают.","Configurations match.")]
   :changes.Select(c=>c.Name+": "+c.Before+" → "+c.After).ToArray();
 }
 public static IReadOnlyList<string> Describe(UserSettings before,UserSettings after,bool ru)
 {
  var changes=Compare(before,after,ru);
  return changes.Count==0?[ru?"Конфигурации совпадают.":"Configurations match."]
   :changes.Select(c=>c.Name+": "+c.Before+" → "+c.After).ToArray();
 }
 public static IReadOnlyList<ConfigurationChange> Compare(UserSettings before,UserSettings after,bool ru)
 {
  if (PawComponentPolicy.Enabled) return CompareCurrent(before,after,ru?"ru":"en");
  var lines=new List<ConfigurationChange>();
  void Change(string name,string oldValue,string newValue){if(oldValue!=newValue)lines.Add(new(name,oldValue,newValue));}
  string Flag(bool value)=>ru?(value?"вкл.":"выкл."):(value?"on":"off");
  string Channel(string value)=>value=="beta"?(ru?"Бета":"Beta"):(ru?"Релиз":"Release");
  string Spawn(string value)=>value=="x2"?"×2":value=="x4"?"×4":"×1";
  Change(ru?"Канал":"Channel",Channel(before.Channel),Channel(after.Channel));
  Change(ru?"Мод":"Mod",GameMod.Name(before.Mod,ru),GameMod.Name(after.Mod,ru));
  Change("Paw's Patch",Flag(GameMod.PawPatchSelected(before)),Flag(GameMod.PawPatchSelected(after)));
  Change(ru?"Только файловые изменения":"File changes only",Flag(before.DataOnly),Flag(after.DataOnly));
  Change(ru?"Частота отрядов":"Roaming frequency",Spawn(before.RoamingSpawnMode),Spawn(after.RoamingSpawnMode));
  Change(PawComponentPolicy.Enabled ? new Localization(ru?"ru":"en")["modules.independent"] : ru?"Враждебность независимых":"Independent hostility",Flag(before.IndependentHostility),Flag(after.IndependentHostility));
  if (!PawComponentPolicy.Enabled || before.DataOnly || after.DataOnly) Change(ru?"Дополнительные отряды":"Additional roaming",Flag(before.AdditionalRoamingCompanies),Flag(after.AdditionalRoamingCompanies));
  Change(ru?"Баланс осады":"Siege balance",Flag(before.SiegeBalance),Flag(after.SiegeBalance));
  Change(ru?"Игнорировать нулевой боевой дух":"Ignore zero morale",Flag(before.IgnoreZeroMorale),Flag(after.IgnoreZeroMorale));
  Change(ru?"Улучшения ботов":"AI improvements",Flag(before.ImprovedAi),Flag(after.ImprovedAi));
  if(before.PureBetaFeatures || after.PureBetaFeatures)
   Change(ru?"Защитники логов":"Lair defenders",Flag(before.PureBetaFeatures && GameMod.PureComponents(before).WoundedLairDefenders),Flag(after.PureBetaFeatures && GameMod.PureComponents(after).WoundedLairDefenders));
  Change(ru?"Большие карты":"Large maps",Flag(before.LargeMapSizes),Flag(after.LargeMapSizes));
  string LanguageName(string code)=>UiLanguages.GameLanguageName(code,ru?"ru":"en");
  Change(ru?"Язык текста":"Text language",LanguageName(GameLanguages.Text(before)),LanguageName(GameLanguages.Text(after)));
  if(before.GameVoiceLanguage is not null || after.GameVoiceLanguage is not null)
   Change(ru?"Язык озвучки":"Speech language",LanguageName(GameLanguages.Voice(before)),LanguageName(GameLanguages.Voice(after)));
  Change(ru?"Цвета игроков":"Player colors",Flag(before.CustomPlayerColors),Flag(after.CustomPlayerColors));
  Change(ru?"Пропуск рассинхронизации":"Continue after desync",Flag(before.DesyncMode=="continue"),Flag(after.DesyncMode=="continue"));
  Change(ru?"Отключение способностей и осколков":"Disable powers and shards",Flag(before.DisablePowersAndShards),Flag(after.DisablePowersAndShards));
  return lines;
 }

 private static IReadOnlyList<ConfigurationChange> CompareCurrent(UserSettings before,UserSettings after,string language)
 {
  before=EffectiveSettings.ForChannel(before); after=EffectiveSettings.ForChannel(after);
  var changes=new List<ConfigurationChange>();
  string T(string ru,string en)=>UiLanguages.Text(language,ru,en);
  void Change(string name,string a,string b){if(a!=b)changes.Add(new(name,a,b));}
  string Flag(bool value)=>T(value?"Вкл.":"Выкл.",value?"On":"Off");
  Change(T("Канал","Channel"),ChannelPresentation.Name(before.Channel,language),ChannelPresentation.Name(after.Channel,language));
  Change(T("Мод","Mod"),GameMod.Name(before.Mod),GameMod.Name(after.Mod));
  Change(T("Только файловые изменения","File changes only"),Flag(before.DataOnly),Flag(after.DataOnly));
  var a=GameplayOptions.Rows(before,language).ToDictionary(r=>r.Id);
  var b=GameplayOptions.Rows(after,language).ToDictionary(r=>r.Id);
  foreach(var id in a.Keys.Union(b.Keys))
  {
   var row=b.GetValueOrDefault(id)??a[id];
   var missing=id=="roaming"?"×1":Flag(false);
   Change(row.Name,a.GetValueOrDefault(id)?.Value??missing,b.GetValueOrDefault(id)?.Value??missing);
  }
  Change(T("Язык текста","Text language"),UiLanguages.GameLanguageName(GameLanguages.Text(before),language),UiLanguages.GameLanguageName(GameLanguages.Text(after),language));
  Change(T("Язык озвучки","Speech language"),UiLanguages.GameLanguageName(GameLanguages.Voice(before),language),UiLanguages.GameLanguageName(GameLanguages.Voice(after),language));
  if(GameLanguages.Voice(before)=="custom"||GameLanguages.Voice(after)=="custom")
   foreach(var group in CustomVoices.Groups)
   {
    string Voice(UserSettings s)=>GameLanguages.Voice(s)=="custom"?CustomVoices.Language(s,group):GameLanguages.Voice(s);
    Change(T("Язык озвучки","Speech language")+" · "+CustomVoices.Label(group,language),
     UiLanguages.GameLanguageName(Voice(before),language),UiLanguages.GameLanguageName(Voice(after),language));
   }
  return changes;
 }
}
