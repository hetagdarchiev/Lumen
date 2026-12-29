using System;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Foundation;
using LocalAuthentication;
using Security;
using static Lumen.L10n;

namespace Lumen.iOS;

sealed class AppleKeys : IDeviceKeys, IBiometricKey
{
    const string Wrapping="device-v2";
    const string Biometric="biometric-v2";
    const string EnrolledFlag="lumen.biometric.enrolled.v2";

    static SecRecord Record(string account)=>new(SecKind.GenericPassword)
    {
        Service="app.lumen.personal.vault",
        Account=account
    };

    static void Check(SecStatusCode status)
    {
        if(status==SecStatusCode.UserCanceled)throw new OperationCanceledException();
        if(status!=SecStatusCode.Success)throw new CryptographicException();
    }

    static byte[] WrappingKey(bool create)
    {
        using var entry=Record(Wrapping);
        using var stored=SecKeyChain.QueryAsData(entry,false,out var status);
        if(status==SecStatusCode.ItemNotFound && create)
        {
            byte[] generated=RandomNumberGenerator.GetBytes(32);
            entry.Accessible=SecAccessible.WhenUnlockedThisDeviceOnly;
            entry.ValueData=NSData.FromArray(generated);
            Check(SecKeyChain.Add(entry));
            return generated;
        }
        Check(status);
        return stored!.ToArray();
    }

    public byte[] Protect(byte[] key)
    {
        var device=WrappingKey(true);
        try
        {
            using var aes=new AesGcm(device,16);
            var box=new byte[60];
            RandomNumberGenerator.Fill(box.AsSpan(0,12));
            aes.Encrypt(box.AsSpan(0,12),key,box.AsSpan(12,32),box.AsSpan(44),"app.lumen.personal.v2"u8);
            return box;
        }
        finally{CryptographicOperations.ZeroMemory(device);}
    }

    public byte[] Unprotect(byte[] box)
    {
        if(box.Length!=60)throw new CryptographicException();
        var device=WrappingKey(false);
        try
        {
            using var aes=new AesGcm(device,16);
            byte[] key=new byte[32];
            aes.Decrypt(box.AsSpan(0,12),box.AsSpan(12,32),box.AsSpan(44),key,"app.lumen.personal.v2"u8);
            return key;
        }
        finally{CryptographicOperations.ZeroMemory(device);}
    }

    public bool Available
    {
        get
        {
            using var context=new LAContext();
            return context.CanEvaluatePolicy(LAPolicy.DeviceOwnerAuthenticationWithBiometrics,out _);
        }
    }

    public bool Enrolled=>NSUserDefaults.StandardUserDefaults.BoolForKey(EnrolledFlag);

    public void Forget()
    {
        using var entry=Record(Biometric);
        var status=SecKeyChain.Remove(entry);
        if(status!=SecStatusCode.ItemNotFound)Check(status);
        NSUserDefaults.StandardUserDefaults.RemoveObject(EnrolledFlag);
    }

    public async Task EnrollAsync(byte[] key)
    {
        using var context=new LAContext();
        var result=await context.EvaluatePolicyAsync(LAPolicy.DeviceOwnerAuthenticationWithBiometrics,Tr("Включить биометрию"));
        if(!result.Item1)throw new OperationCanceledException();
        Forget();
        using var entry=Record(Biometric);
        using var control=new SecAccessControl(SecAccessible.WhenPasscodeSetThisDeviceOnly,SecAccessControlCreateFlags.BiometryCurrentSet);
        entry.AccessControl=control;
        entry.ValueData=NSData.FromArray(key);
        Check(SecKeyChain.Add(entry));
        NSUserDefaults.StandardUserDefaults.SetBool(true,EnrolledFlag);
    }

    public Task<byte[]> UnlockAsync()=>Task.Run(()=>
    {
        using var context=new LAContext { LocalizedReason=Tr("Войти по биометрии"),LocalizedFallbackTitle="" };
        using var query=Record(Biometric);
        query.AuthenticationContext=context;
        using var secret=SecKeyChain.QueryAsData(query,false,out var status);
        Check(status);
        return secret!.ToArray();
    });
}
