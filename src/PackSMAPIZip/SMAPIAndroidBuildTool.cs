using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Mono.Cecil;

namespace PackSMAPIZip;

internal class SMAPIAndroidBuildTool
{
    AssemblyDefinition? assembly = null;
    ModuleDefinition mainModule;
    TypeDefinition SMAPIAndroidBuild_TypeDef;
    public SMAPIAndroidBuildTool(string smapiDllFilePath)
    {
        this.assembly = AssemblyDefinition.ReadAssembly(smapiDllFilePath);
        this.mainModule = this.assembly.MainModule;
        this.SMAPIAndroidBuild_TypeDef = this.FindType("StardewModdingAPI.Android.AndroidBuildInfo")
            ?? throw new InvalidOperationException("Couldn't find AndroidBuildInfo in the SMAPI assembly.");
    }
    private TypeDefinition? FindType(string fname)
        => this.mainModule.Types.SingleOrDefault(t => t.FullName == fname);

    public string GetSMAPIVersion()
    {
        var constantsType = this.mainModule.Types.Single(t => t.FullName == "StardewModdingAPI.EarlyConstants");
        var RawApiVersionForAndroidField = constantsType.Fields.Single(p => p.Name == "RawApiVersionForAndroid");
        return RawApiVersionForAndroidField.Constant as string
            ?? throw new InvalidOperationException("Couldn't read RawApiVersionForAndroid from the SMAPI assembly.");
    }

    public object ReadConstant(TypeDefinition constantsType, string fieldName)
    {
        return constantsType.Fields.Single(p => p.Name == fieldName).Constant;
    }


    /// <summary>Get the git commit hash recorded in the assembly (older assemblies recorded the build time in BuildCode).</summary>
    public string GetCommitHash()
    {
        FieldDefinition? field = this.SMAPIAndroidBuild_TypeDef.Fields
            .SingleOrDefault(p => p.Name == "CommitHash")
            ?? this.SMAPIAndroidBuild_TypeDef.Fields.SingleOrDefault(p => p.Name == "BuildCode");
        return field?.Constant as string
            ?? throw new InvalidOperationException("CommitHash constant is missing from the SMAPI assembly.");
    }

    /// <summary>Get whether the assembly was built from a working tree with uncommitted changes.</summary>
    public bool IsDirty()
    {
        return this.SMAPIAndroidBuild_TypeDef.Fields
            .SingleOrDefault(p => p.Name == "IsDirty")?.Constant is bool isDirty && isDirty;
    }

    /// <summary>Get the build type recorded in the assembly: <c>Release</c> or <c>Debug</c>.</summary>
    public string GetBuildType()
    {
        // assemblies built before BuildType existed are unverified test builds
        string? buildType = this.SMAPIAndroidBuild_TypeDef.Fields
            .SingleOrDefault(p => p.Name == "BuildType")?.Constant as string;
        return buildType is "Release" ? "Release" : "Debug";
    }

    /// <summary>Get the Unix build timestamp recorded in the assembly (older assemblies stored it in BuildCode).</summary>
    public long GetBuildTimestamp()
    {
        FieldDefinition? field = this.SMAPIAndroidBuild_TypeDef.Fields
            .SingleOrDefault(p => p.Name == "BuildTimestamp");
        if (field?.Constant is long timestamp)
            return timestamp;

        string? legacyBuildCode = this.SMAPIAndroidBuild_TypeDef.Fields
            .SingleOrDefault(p => p.Name == "BuildCode")?.Constant as string;
        if (long.TryParse(legacyBuildCode, out long legacyTimestamp))
            return legacyTimestamp;

        throw new InvalidOperationException("BuildTimestamp constant is missing from the SMAPI assembly.");
    }
}
