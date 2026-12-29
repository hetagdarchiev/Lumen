using Lumen.Relay;

var data=Environment.GetEnvironmentVariable("LUMEN_DATA")??Path.Combine(AppContext.BaseDirectory,"rooms");
var tokenFile=Environment.GetEnvironmentVariable("LUMEN_SETUP_TOKEN_FILE");
var token=string.IsNullOrEmpty(tokenFile)
    ?Environment.GetEnvironmentVariable("LUMEN_SETUP_TOKEN")??""
    :File.ReadAllText(tokenFile).TrimEnd('\r','\n');
await RelayHost.Build(args,data,token).RunAsync();
