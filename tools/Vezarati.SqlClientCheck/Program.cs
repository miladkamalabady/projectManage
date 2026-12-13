using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;

Console.WriteLine("OS: "+RuntimeInformation.OSDescription);
Console.WriteLine("Process architecture: "+RuntimeInformation.ProcessArchitecture);
Console.WriteLine("OS architecture: "+RuntimeInformation.OSArchitecture);
if(args.Contains("--expect-windows")&&!OperatingSystem.IsWindows())
{
 Console.Error.WriteLine("This deployment targets Windows IIS. Use a publish for your operating system instead of copying Windows binaries.");return 2;
}
if(args.Contains("--expect-windows")&&RuntimeInformation.ProcessArchitecture!=Architecture.X64)
{
 Console.Error.WriteLine("This package requires the x64 dotnet host. Use 64-bit dotnet and a 64-bit IIS app pool.");return 2;
}
try
{
 var path=typeof(SqlConnection).Assembly.Location;
 Console.WriteLine("Loaded SqlClient: "+path);
 Console.WriteLine("Assembly version: "+typeof(SqlConnection).Assembly.GetName().Version);
 Console.WriteLine("Driver size: "+new FileInfo(path).Length);
 Console.WriteLine("Driver SHA256: "+Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));
 using var connection=new SqlConnection("Server=localhost;Database=master;Integrated Security=true;TrustServerCertificate=true");
 Console.WriteLine("PASS: SqlConnection constructed. No database connection was opened.");return 0;
}
catch(PlatformNotSupportedException)
{
 Console.Error.WriteLine("FAIL: A non-executable SqlClient assembly was loaded. Deploy the complete publish output, including its matching .deps.json and runtime files. Do not copy assemblies from ref/ or lib/ NuGet directories.");return 1;
}
catch(Exception error){Console.Error.WriteLine(error.GetType().Name+": "+error.Message);return 1;}
