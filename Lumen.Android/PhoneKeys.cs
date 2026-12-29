using System;
using System.IO;
using System.Threading.Tasks;
using System.Security.Cryptography;
using Android.Content;
using Android.Hardware.Biometrics;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using CipherMode=Javax.Crypto.CipherMode;
using Javax.Crypto.Spec;
using static Lumen.L10n;

namespace Lumen.Droid;

/// <summary>Android generates the wrapping key. Only the wrapped journal key
/// leaves AndroidKeyStore. Do not silently regenerate a missing key on read.</summary>
sealed class PhoneKeys : IDeviceKeys
{
    internal static readonly PhoneKeys Instance=new();
    const string DeviceAlias="app.lumen.local.v2";
    internal const string BioAlias="app.lumen.biometry.v2";

    static KeyStore Store()
    {
        var store=KeyStore.GetInstance("AndroidKeyStore")!;
        store.Load(null);
        return store;
    }

    internal static void EraseBiometry()
    {
        using var store=Store();
        if(store.ContainsAlias(BioAlias))store.DeleteEntry(BioAlias);
    }

    internal static Cipher Begin(string alias,byte[]? sealedKey)
    {
        using var store=Store();
        if(!store.ContainsAlias(alias))
        {
            if(sealedKey!=null)throw new CryptographicException();
            using var generator=KeyGenerator.GetInstance("AES","AndroidKeyStore")!;
            using var builder=new KeyGenParameterSpec.Builder(alias,KeyStorePurpose.Encrypt|KeyStorePurpose.Decrypt);
            builder.SetKeySize(256);
            builder.SetBlockModes(KeyProperties.BlockModeGcm!);
            builder.SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone!);
            if(alias==BioAlias)
            {
                builder.SetUserAuthenticationRequired(true);
                if(OperatingSystem.IsAndroidVersionAtLeast(30))
                    builder.SetUserAuthenticationParameters(0,(int)KeyPropertiesAuthType.BiometricStrong);
            }
            generator.Init(builder.Build());
            using var generated=generator.GenerateKey();
        }
        using var key=store.GetKey(alias,null)??throw new CryptographicException();
        var cipher=Cipher.GetInstance("AES/GCM/NoPadding")!;
        if(sealedKey==null)cipher.Init(CipherMode.EncryptMode,key);
        else
        {
            if(sealedKey.Length!=60)throw new CryptographicException();
            using var parameters=new GCMParameterSpec(128,sealedKey[..12]);
            cipher.Init(CipherMode.DecryptMode,key,parameters);
        }
        return cipher;
    }

    internal static byte[] Wrap(Cipher cipher,byte[] key)
    {
        var nonce=cipher.GetIV()!;
        if(nonce.Length!=12||key.Length!=32)throw new CryptographicException();
        return [..nonce,..cipher.DoFinal(key)!];
    }

    public byte[] Protect(byte[] key)
    {
        using var cipher=Begin(DeviceAlias,null);
        return Wrap(cipher,key);
    }

    public byte[] Unprotect(byte[] box)
    {
        using var cipher=Begin(DeviceAlias,box);
        return cipher.DoFinal(box[12..])!;
    }
}

sealed class PhoneBiometrics(MainActivity activity) : IBiometricKey
{
    const int Strong=0x000F; // BiometricManager.Authenticators.BIOMETRIC_STRONG
    string FileName=>Path.Combine(activity.NoBackupFilesDir!.AbsolutePath,"biometric.bin");
    public bool Available
    {
        get
        {
            if(OperatingSystem.IsAndroidVersionAtLeast(29))
            {
                if(activity.GetSystemService(Context.BiometricService) is not BiometricManager manager)return false;
                if(OperatingSystem.IsAndroidVersionAtLeast(30))return (int)manager.CanAuthenticate(Strong)==0;
#pragma warning disable CA1422
                return (int)manager.CanAuthenticate()==0;
            }
            return OperatingSystem.IsAndroidVersionAtLeast(28) &&
                activity.GetSystemService(Context.FingerprintService) is Android.Hardware.Fingerprints.FingerprintManager
                { IsHardwareDetected:true,HasEnrolledFingerprints:true };
#pragma warning restore CA1422
        }
    }

    public bool Enrolled=>File.Exists(FileName);

    public void Forget()
    {
        PhoneKeys.EraseBiometry();
        File.Delete(FileName);
    }

    public async Task EnrollAsync(byte[] key)
    {
        if(!OperatingSystem.IsAndroidVersionAtLeast(28)||!Available)throw new PlatformNotSupportedException();
        Forget();
        using var cipher=PhoneKeys.Begin(PhoneKeys.BioAlias,null);
        var verified=await Authenticate(cipher);
        LocalVault.WriteAtomic(FileName,PhoneKeys.Wrap(verified,key));
    }

    public async Task<byte[]> UnlockAsync()
    {
        if(!OperatingSystem.IsAndroidVersionAtLeast(28)||!Available||new FileInfo(FileName).Length!=60)
            throw new CryptographicException();
        byte[] box=File.ReadAllBytes(FileName);
        using var cipher=PhoneKeys.Begin(PhoneKeys.BioAlias,box);
        var verified=await Authenticate(cipher);
        return verified.DoFinal(box[12..])!;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android28.0")]
    async Task<Cipher> Authenticate(Cipher cipher)
    {
        var done=new TaskCompletionSource<Cipher>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation=new Android.OS.CancellationSignal();
        using var builder=new BiometricPrompt.Builder(activity);
        builder.SetTitle(Tr("Люмен"));
        builder.SetNegativeButton(Tr("Отмена"),activity.MainExecutor!,new Cancel(done));
        if(OperatingSystem.IsAndroidVersionAtLeast(30))builder.SetAllowedAuthenticators(Strong);
        using var prompt=builder.Build()!;
        using var operation=new BiometricPrompt.CryptoObject(cipher);
        prompt.Authenticate(operation,cancellation,activity.MainExecutor!,new Callback(done));
        try{return await done.Task.WaitAsync(TimeSpan.FromSeconds(90));}
        finally{if(!done.Task.IsCompleted)cancellation.Cancel();}
    }

    sealed class Cancel(TaskCompletionSource<Cipher> task) : Java.Lang.Object, IDialogInterfaceOnClickListener
    {
        public void OnClick(IDialogInterface? dialog,int which)=>task.TrySetCanceled();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android28.0")]
    sealed class Callback(TaskCompletionSource<Cipher> task) : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result)
        {
            if(result?.CryptoObject?.Cipher is {} cipher)task.TrySetResult(cipher);
            else task.TrySetException(new CryptographicException());
        }
        public override void OnAuthenticationError(BiometricErrorCode code,Java.Lang.ICharSequence? message)
            =>task.TrySetCanceled();
    }
}
