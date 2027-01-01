using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

namespace AdvanceText {
  // Somente o EXE na raiz do ZIP tem um destino. Nunca extrair pastas ou nomes do pacote.
  internal static class LiveInstall {
    const string Editor="Advance-Text.exe";
    const int MaxExe=32*1024*1024;
    const string Prefix="--live-update=";
    static string EventName(string token){return @"Local\AdvanceText.Update."+token;}
    static string Digest(Stream file){
      file.Position=0;
      using(var sha=SHA256.Create())return "sha256:"+BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
    }
    static string Digest(string path){
      using(var input=File.OpenRead(path))return Digest(input);
    }
    static void Regular(string file){
      if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)
        throw new IOException("Live-Update cannot replace a link.");
    }
    static string Extract(GitHubUpdates.Asset asset,string zip,string stage,CancellationToken cancel,ref bool created){
      using(var input=File.OpenRead(zip)){
        if(input.Length!=asset.Size || !String.Equals(Digest(input),asset.Digest,StringComparison.OrdinalIgnoreCase))
          throw new InvalidDataException("Update package verification failed.");
        input.Position=0;
        using(var archive=new ZipArchive(input,ZipArchiveMode.Read)){
          ZipArchiveEntry exe=null;
          foreach(var entry in archive.Entries){
            if(!String.Equals(entry.FullName,Editor,StringComparison.OrdinalIgnoreCase))continue;
            if(exe!=null || entry.FullName!=Editor || entry.Length<1 || entry.Length>MaxExe)
              throw new InvalidDataException("Invalid or duplicate editor in the update.");
            exe=entry;
          }
          if(exe==null)throw new InvalidDataException("The package has no editor.");
          using(var source=exe.Open())
          using(var output=new MemoryStream()){
            var bytes=new byte[32768];int n;
            while((n=source.Read(bytes,0,bytes.Length))!=0){
              cancel.ThrowIfCancellationRequested();
              if(output.Length+n>exe.Length)throw new InvalidDataException("Invalid editor size.");
              output.Write(bytes,0,n);
            }
            if(output.Length!=exe.Length)throw new InvalidDataException("Incomplete editor.");
            using(var file=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
              created=true;output.WriteTo(file);file.Flush(true);
            }
            return Digest(output);
          }
        }
      }
    }

    internal static void Install(GitHubUpdates.Asset asset,string zip,CancellationToken cancel){
      string current=Application.ExecutablePath,dir=Path.GetDirectoryName(current);
      if(!String.Equals(Path.GetFileName(current),Editor,StringComparison.OrdinalIgnoreCase))
        throw new IOException("Keep the file name Advance-Text.exe to use Live-Update.");
      Regular(current);
      string token=Guid.NewGuid().ToString("N");
      string stage=Path.Combine(dir,".update-"+token+".tmp");
      string backup=Path.Combine(dir,"Advance-Text-"+GitHubUpdates.Current.ToString(3)+"-"+token.Substring(0,8)+".bak");
      string gate=Path.Combine(dir,".advance-text-update.lock");
      using(var guard=new FileStream(gate,FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){
        var old=AssemblyName.GetAssemblyName(current);
        if(old.Version!=GitHubUpdates.Current || asset.Number==null || asset.Number<=GitHubUpdates.Current)
          throw new InvalidDataException("The installed version changed. Restart the editor.");
        string original=Digest(current);
        if(File.Exists(stage) || File.Exists(backup))throw new IOException("Update file name already in use.");
        bool created=false;
        try{
          string expected=Extract(asset,zip,stage,cancel,ref created);
          var candidate=AssemblyName.GetAssemblyName(stage);
          if(candidate.Name!=old.Name || candidate.ProcessorArchitecture!=old.ProcessorArchitecture ||
             candidate.Version!=new Version(asset.Number.Major,asset.Number.Minor,asset.Number.Build,0))
            throw new InvalidDataException("The editor does not match the selected release.");
          cancel.ThrowIfCancellationRequested();
          if(Digest(stage)!=expected || Digest(current)!=original)
            throw new IOException("The editor changed during the update.");
          using(var ready=new EventWaitHandle(false,EventResetMode.AutoReset,EventName(token)))
          using(var accept=new EventWaitHandle(false,EventResetMode.AutoReset,EventName(token)+".accept")){
            cancel.ThrowIfCancellationRequested();
            try{
              File.Replace(stage,current,backup);
              created=false;
              if(Digest(backup)!=original)throw new IOException("The previous file changed.");
              using(var locked=File.OpenRead(current)){
                if(Digest(locked)!=expected)throw new IOException("The new editor failed verification.");
                cancel.ThrowIfCancellationRequested();
                var info=new ProcessStartInfo(current,Prefix+token){WorkingDirectory=dir,UseShellExecute=false};
                using(var next=Process.Start(info)){
                  if(next==null)throw new IOException("Cannot restart the editor.");
                  var timer=Stopwatch.StartNew();
                  while(!ready.WaitOne(80)){
                    cancel.ThrowIfCancellationRequested();
                    if(next.HasExited || timer.ElapsedMilliseconds>=25000)
                      throw new IOException("The new editor did not finish starting.");
                  }
                  cancel.ThrowIfCancellationRequested();
                  if(next.HasExited || !accept.Set())throw new IOException("The new editor was closed.");
                }
              }
            }catch(Exception failure){
              // ReplaceFile pode ter deixado somente a cópia de segurança.
              try{
                if(File.Exists(backup)){
                  // O arquivo .bak ainda pode estar mapeado pelo editor aberto.
                  // Repor a partir de uma cópia e conferir antes de liberar o usuário.
                  if(Digest(backup)!=original)throw new IOException("Invalid backup.");
                  if(!File.Exists(current))File.Copy(backup,current);
                  else if(Digest(current)==expected){
                    File.Copy(backup,stage);created=true;
                    if(Digest(stage)!=original)throw new IOException("Invalid recovery copy.");
                    File.Replace(stage,current,null);created=false;
                  }
                }
                if(Digest(current)!=original)throw new IOException();
              }catch(Exception restore){
                throw new IOException(L.T("Could not confirm recovery. Check the editor and backup before closing:")+"\r\n"+backup+"\r\n"+L.T(restore.Message),failure);
              }
              throw new IOException(L.T("The previous editor was kept.")+"\r\n"+L.T(failure.Message),failure);
            }
          }
        }finally{
          if(created)RemoveTemporary(stage);
        }
      }
    }
    internal static void RemoveTemporary(string path){
      try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
    }

    // A nova janela só aparece se o processo anterior aceitar a troca.
    internal static bool StartUpdated(string[] args){
      if(args.Length!=1 || !args[0].StartsWith(Prefix,StringComparison.Ordinal))return false;
      string token=args[0].Substring(Prefix.Length);
      Guid id;
      if(!Guid.TryParseExact(token,"N",out id))return true;
      try{
        using(var ready=EventWaitHandle.OpenExisting(EventName(token)))
        using(var accept=EventWaitHandle.OpenExisting(EventName(token)+".accept"))
        using(var form=new MainForm()){
          form.ConfirmStart=delegate{return ready.Set() && accept.WaitOne(5000);};
          // Não reler ou gravar WarningShown durante a transição.
          Application.Run(form);
        }
      }catch(WaitHandleCannotBeOpenedException){}
      return true;
    }
  }
}
