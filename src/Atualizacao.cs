using System;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdvanceText {
  // A consulta só começa no botão Check. Não lê a ROM nem o índice.
  internal static class GitHubUpdates {
    const string Project="evferreirajunior-lang/A-Text-Renew-Unofficial";
    const string Latest="https://api.github.com/repos/"+Project+"/releases/latest";
    const int MaxMetadata=1024*1024, MaxPackage=64*1024*1024;
    internal static readonly Version Current=typeof(GitHubUpdates).Assembly.GetName().Version;

    [DataContract]
    sealed class Release {
      [DataMember(Name="draft",IsRequired=true)] public bool Draft {get;set;}
      [DataMember(Name="prerelease",IsRequired=true)] public bool Preview {get;set;}
      [DataMember(Name="tag_name",IsRequired=true)] public string Tag {get;set;}
      [DataMember(Name="assets")] public Asset[] Assets {get;set;}
    }
    [DataContract]
    internal sealed class Asset {
      [DataMember(Name="name")] public string Name {get;set;}
      [DataMember(Name="size")] public long Size {get;set;}
      [DataMember(Name="browser_download_url")] public string Url {get;set;}
      [DataMember(Name="state")] public string State {get;set;}
      [DataMember(Name="digest")] public string Digest {get;set;}
      internal Version Number;
    }

    internal static Asset Parse(Stream json,Version current){
      var serializer=new DataContractJsonSerializer(typeof(Release));
      var info=(Release)serializer.ReadObject(json);
      Version version;
      if(info==null || info.Draft || info.Preview ||
         !Regex.IsMatch(info.Tag??"",@"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") ||
         !Version.TryParse(info.Tag.Substring(1),out version) || info.Tag!="v"+version)
        throw new InvalidDataException("Invalid release version.");
      if(new Version(version.Major,version.Minor,version.Build,0)<=current)return null;
      string name="A-Text-Renew-Unofficial-"+version+"-win-x86.zip";
      string url="https://github.com/"+Project+"/releases/download/"+info.Tag+"/"+name;
      Asset found=null;
      foreach(var asset in info.Assets??new Asset[0]){
        if(asset==null || asset.Name!=name)continue;
        if(found!=null || asset.Url!=url || asset.State!="uploaded" ||
           asset.Size<1 || asset.Size>MaxPackage ||
           !Regex.IsMatch(asset.Digest??"",@"\Asha256:[0-9a-fA-F]{64}\z"))
          throw new InvalidDataException("The release package could not be verified.");
        asset.Number=version;
        found=asset;
      }
      if(found==null)throw new InvalidDataException("The Windows package is missing from this release.");
      return found;
    }

    internal static bool Allowed(Uri uri){
      if(uri==null || !uri.IsAbsoluteUri || uri.Scheme!="https" || !uri.IsDefaultPort ||
         uri.UserInfo.Length!=0 || uri.Fragment.Length!=0)return false;
      return uri.Host=="release-assets.githubusercontent.com" ||
             uri.Host=="objects.githubusercontent.com" ||
             uri.Host=="github-releases.githubusercontent.com";
    }
    static void ReadResponse(string url,bool download,CancellationToken cancel,Action<Stream> receive){
      // TLS 1.2 também em aplicações .NET Framework mais antigas.
      if(ServicePointManager.SecurityProtocol!=(SecurityProtocolType)0)
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
      Uri address=new Uri(url);
      for(int redirects=0;redirects<=3;redirects++){
        cancel.ThrowIfCancellationRequested();
        var request=(HttpWebRequest)WebRequest.Create(address);
        request.UserAgent="A-Text-Renew-Unofficial/"+Current.ToString(3);
        request.Accept=download?"application/octet-stream":"application/vnd.github+json";
        request.AllowAutoRedirect=false;
        request.Timeout=20000;
        request.ReadWriteTimeout=20000;
        using(cancel.Register(request.Abort))
        using(var response=(HttpWebResponse)request.GetResponse()){
          int code=(int)response.StatusCode;
          if(download && (code==301 || code==302 || code==303 || code==307 || code==308)){
            if(!Uri.TryCreate(response.Headers["Location"],UriKind.Absolute,out address) || !Allowed(address))
              throw new InvalidDataException("Unexpected download location.");
            continue;
          }
          if(code!=200)throw new InvalidDataException("Unexpected response from GitHub.");
          using(var input=response.GetResponseStream())receive(input);
          return;
        }
      }
      throw new InvalidDataException("Too many redirects.");
    }

    internal static Asset LatestFor(Version version,CancellationToken cancel){
      using(var json=new MemoryStream()){
        ReadResponse(Latest,false,cancel,delegate(Stream input){
          var buf=new byte[8192];int n;
          while((n=input.Read(buf,0,buf.Length))>0){
            cancel.ThrowIfCancellationRequested();
            if(json.Length+n>MaxMetadata)throw new InvalidDataException("Release information is too large.");
            json.Write(buf,0,n);
          }
        });
        json.Position=0;
        return Parse(json,version);
      }
    }

    internal static void Download(Asset asset,string file,CancellationToken cancel,IProgress<int> progress){
      ReadResponse(asset.Url,true,cancel,input=>Save(input,asset,file,cancel,progress));
    }
    internal static void Save(Stream input,Asset asset,string file,CancellationToken cancel,IProgress<int> progress){
      if(!String.Equals(Path.GetExtension(file),".zip",StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Choose a ZIP file name.");
      if(File.Exists(file))throw new IOException("Choose a new file name. The file already exists.");
      string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file)),Path.GetRandomFileName()+".part");
      bool created=false;
      try{
        using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
          created=true;
          long total=0;
          var buffer=new byte[32768];int n;
          while((n=input.Read(buffer,0,buffer.Length))>0){
            cancel.ThrowIfCancellationRequested();
            total+=n;
            if(total>asset.Size)throw new InvalidDataException("Download exceeds the expected size.");
            output.Write(buffer,0,n);
            if(progress!=null)progress.Report((int)total);
          }
          if(total!=asset.Size)throw new InvalidDataException("Incomplete download.");
          output.Position=0;
          using(var sha=SHA256.Create()){
            string digest="sha256:"+BitConverter.ToString(sha.ComputeHash(output)).Replace("-","");
            if(!String.Equals(digest,asset.Digest,StringComparison.OrdinalIgnoreCase))
              throw new InvalidDataException("SHA-256 mismatch. Download discarded.");
          }
        }
        cancel.ThrowIfCancellationRequested();
        File.Move(temp,file);
        created=false;
      }finally{
        if(created)File.Delete(temp);
      }
    }
  }

  sealed partial class UpdateDialog {
    readonly Label status,counter;
    readonly ProgressBar bar;
    readonly XP check;
    CancellationTokenSource active;
    bool closing;
    internal bool Restarted {get;private set;}
    protected override void OnFormClosing(FormClosingEventArgs e){
      if(active!=null){
        e.Cancel=true;
        closing=true;
        status.Text=L.T("Cancelling...");
        active.Cancel();
      }
      base.OnFormClosing(e);
    }
    async void Check(){
      if(active!=null)return;
      check.Enabled=false;
      bar.Value=0;bar.Style=ProgressBarStyle.Marquee;
      status.Text=L.T("Checking GitHub...");
      counter.Text=L.F("Installed version {0}",GitHubUpdates.Current.ToString(3));
      active=new CancellationTokenSource();
      var cancel=active.Token;
      try{
        var asset=await Task.Run(()=>GitHubUpdates.LatestFor(GitHubUpdates.Current,cancel),cancel);
        cancel.ThrowIfCancellationRequested();
        bar.Style=ProgressBarStyle.Blocks;
        if(asset==null){
          status.Text=L.T("You are up to date.");
          return;
        }
        status.Text=L.F("Version {0} is available.",asset.Number);
        counter.Text=L.F("{0:N0} bytes",asset.Size);
        var owner=(MainForm)Owner;
        if(owner.PendingText){
          Msg("Save or discard your text changes before updating. No files were changed.","Live-Update",MessageBoxIcon.Warning);
          return;
        }
        if(!Ask(L.F("Download and install version {0} from GitHub?\r\n\r\nThe editor will restart and close the current ROM. Your ROM and INI files will stay unchanged.",asset.Number),"Live-Update"))return;
        string target=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".download-"+Guid.NewGuid().ToString("N")+".zip");
        bar.Maximum=(int)asset.Size;
        status.Text=L.T("Downloading...");
        active.CancelAfter(TimeSpan.FromMinutes(5));
        var progress=new Progress<int>(n=>{
          if(active!=null && active.Token==cancel && !cancel.IsCancellationRequested){
            bar.Value=n;
            counter.Text=L.F("Downloaded {0:N0} of {1:N0} bytes",n,asset.Size);
          }
        });
        await Task.Run(()=>GitHubUpdates.Download(asset,target,cancel,progress),cancel);
        try{
          cancel.ThrowIfCancellationRequested();
          if(owner.PendingText)throw new IOException("Save your text changes before updating.");
          bar.Value=bar.Maximum;
          counter.Text=L.T("SHA-256 verified.");
          status.Text=L.T("Installing and restarting...");
          await Task.Run(()=>LiveInstall.Install(asset,target,cancel),cancel);
          Restarted=true;
          closing=true;
        }finally{LiveInstall.RemoveTemporary(target);}
      }catch(Exception error){
        if(!closing){
          status.Text=L.T("Update failed.");
          string message=error is UnauthorizedAccessException?"The editor folder is not writable. Move the editor and your INI folder to a writable location.":
            error is IOException || error is InvalidDataException?error.Message:"Could not check or install the release. Please try again later.";
          var web=error as WebException;
          if(web!=null){
            var response=web.Response as HttpWebResponse;
            if(response!=null){
              if(response.StatusCode==HttpStatusCode.NotFound)message="No release or package was found on GitHub.";
              if((int)response.StatusCode==403 || (int)response.StatusCode==429)
                message="GitHub refused this request. Please try again later.";
              response.Dispose();
            }
          }
          if(cancel.IsCancellationRequested)message="Download timed out.";
          Msg(message,"Live-Update",MessageBoxIcon.Warning);
        }
      }finally{
        bar.Style=ProgressBarStyle.Blocks;
        active.Dispose();active=null;
        check.Enabled=true;
        if(closing)Close();
      }
    }
  }
}
