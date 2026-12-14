using System.Security.Cryptography;

namespace Zephyr;
public partial class Main {
    static bool WrongDatabaseKey(Exception error)=>error is IOException&&
        error.Message.Contains("wrong database encryption key",StringComparison.OrdinalIgnoreCase);

    void ShowRecovery(){
        Toast.Visibility=Visibility.Collapsed;
        Prompt("Не удалось открыть базу",
            "Ключ профиля не подходит к локальной базе или недоступен. API ID и API Hash не заменяют этот ключ.");
        Problem.Text="Можно войти заново в отдельном профиле. Старая база останется на диске. Секретные чаты и локальные данные из неё в новый профиль не переносятся.";
        Recover.Visibility=Visibility.Visible;
        Reset.Visibility=Visibility.Collapsed;
    }

    void RecoverProfile(object sender,RoutedEventArgs e){
        if(test||closing||phase!="WaitTdlibParameters"||!Recover.IsEnabled)return;
        if(MessageBox.Show(this,"Создать отдельный профиль и перезапустить ZephyrGram? Для входа потребуется снова авторизоваться в Telegram. Старые файлы сохранятся.",
            "Новый профиль",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        Recover.IsEnabled=false;
        try{
            Config.PrepareProfile(config);
            restartProfile=true;Close();
        }catch(Exception ex){
            Recover.IsEnabled=true;Problem.Text="Не удалось создать профиль. "+ex.Message;
        }
    }

    async Task ProfileRecoveryTest(string root,Config saved){
        if(!test||root!=Config.Home||!Config.HasDatabase())throw new InvalidDataException("Temporary profile missing");
        async Task Probe(Config candidate,bool expectFailure){
            var probe=new Td();
            var phone=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            probe.Update+=update=>{
                if(update["authorization_state"].Kind()=="authorizationStateWaitPhoneNumber")phone.TrySetResult();
            };
            probe.Start();
            try{
                await probe.Ask("getOption",new{name="version"});
                // TDLib applies this queued option only after setTdlibParameters.
                probe.Fire("setNetworkType",new{type=Obj("networkTypeNone")});
                try{await SetParameters(probe,Config.Root,candidate);}
                catch(IOException ex)when(expectFailure&&WrongDatabaseKey(ex)){
                    phase="WaitTdlibParameters";ready=false;Gate.Visibility=Visibility.Visible;Shell.Visibility=Visibility.Collapsed;
                    Error(ex);
                    if(Recover.Visibility!=Visibility.Visible||Next.Visibility==Visibility.Visible)
                        throw new InvalidDataException("Recovery action not offered");
                    Capture("recovery.png");return;
                }
                if(expectFailure)throw new InvalidDataException("Rejected key expected");
                await phone.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }finally{
                probe.Fire("close");
                await probe.Done.Task.WaitAsync(TimeSpan.FromSeconds(8));
                await probe.ReceiverStopped.Task.WaitAsync(TimeSpan.FromSeconds(4));
            }
        }
        byte[] original=File.ReadAllBytes(Path.Combine(root,"profile.bin"));
        var mismatch=saved with{Key=RandomNumberGenerator.GetBytes(32)};
        await Probe(mismatch,true);
        Config.PrepareProfile(mismatch);
        if(Config.Root!=root)throw new InvalidDataException("Changed active path before restart");
        Config.SelectProfile();
        var fresh=Config.Load();
        if(fresh==null||Config.Root==root||Config.HasDatabase()||fresh.Key.SequenceEqual(mismatch.Key)||fresh.Key.SequenceEqual(saved.Key)||
            fresh.Id!=saved.Id||fresh.Hash!=saved.Hash||!original.SequenceEqual(File.ReadAllBytes(Path.Combine(root,"profile.bin"))))
            throw new InvalidDataException("Isolation of recovered profile");
        await Probe(fresh,false);
        Config.SelectProfile();
        await Probe(Config.Load(),false);
        Config.PrepareProfile(null);
        Config.SelectProfile();
        if(Config.Root==root||Config.Load()!=null||Config.HasDatabase())throw new InvalidDataException("Profile without credentials");
        var empty=Config.Root;
        var second=new Config(10002,new string('b',32),RandomNumberGenerator.GetBytes(32));
        second.Save();Config.SelectProfile();
        if(Config.Root!=empty)throw new InvalidDataException("New profile selection lost");
        await Probe(Config.Load(),false);
        // Verify that the original database can still be opened with its original key.
        File.Delete(Path.Combine(root,"active-profile.txt"));
        Config.SelectProfile();
        await Probe(Config.Load(),false);
    }
}
