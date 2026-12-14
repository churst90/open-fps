using System.Runtime.InteropServices;

namespace OpenFPS.Native.SteamAudio;

/// <summary>
/// P/Invoke bindings for the Steam Audio (phonon) simulation API: scene, meshes, simulator, sources
/// and effects. Struct layouts are transcribed from phonon.h 4.8.1 and must match the C ABI
/// exactly: a wrong field or order corrupts native memory. Steam Audio is -z forward; every world
/// coordinate goes through <see cref="World"/>.
/// </summary>
internal static partial class Phonon
{
    // --- enums (as int constants) ---
    public const int IPL_SCENETYPE_DEFAULT = 0;
    /// <summary>Intel's Embree, built into the shipped Linux and Windows x64 libraries: builds and traces
    /// faster than the default, and traces instanced sub-scenes properly (docs/GEOMETRY.md 6.4).</summary>
    public const int IPL_SCENETYPE_EMBREE = 1;

    public const int IPL_SIMULATIONFLAGS_DIRECT = 1 << 0;
    public const int IPL_SIMULATIONFLAGS_REFLECTIONS = 1 << 1;

    public const int IPL_DIRECTSIMULATIONFLAGS_DISTANCEATTENUATION = 1 << 0;
    public const int IPL_DIRECTSIMULATIONFLAGS_AIRABSORPTION = 1 << 1;
    public const int IPL_DIRECTSIMULATIONFLAGS_DIRECTIVITY = 1 << 2;
    public const int IPL_DIRECTSIMULATIONFLAGS_OCCLUSION = 1 << 3;
    public const int IPL_DIRECTSIMULATIONFLAGS_TRANSMISSION = 1 << 4;

    public const int IPL_OCCLUSIONTYPE_RAYCAST = 0;
    public const int IPL_OCCLUSIONTYPE_VOLUMETRIC = 1;

    public const int IPL_REFLECTIONEFFECTTYPE_CONVOLUTION = 0;
    public const int IPL_REFLECTIONEFFECTTYPE_PARAMETRIC = 1;
    public const int IPL_REFLECTIONEFFECTTYPE_HYBRID = 2;

    // --- geometry / coordinate structs ---
    [StructLayout(LayoutKind.Sequential)]
    public struct IPLCoordinateSpace3 { public IPLVector3 right, up, ahead, origin; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLTriangle { public int i0, i1, i2; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLMaterial { public float absLow, absMid, absHigh, scattering, transLow, transMid, transHigh; }

    // --- creation settings ---
    [StructLayout(LayoutKind.Sequential)]
    public struct IPLSceneSettings
    {
        public int type;                // IPLSceneType
        public IntPtr closestHitCallback, anyHitCallback, batchedClosestHitCallback, batchedAnyHitCallback;
        public IntPtr userData;
        public IntPtr embreeDevice, radeonRaysDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLStaticMeshSettings
    {
        public int numVertices, numTriangles, numMaterials;
        public IntPtr vertices;         // IPLVector3*
        public IntPtr triangles;        // IPLTriangle*
        public IntPtr materialIndices;  // IPLint32*
        public IntPtr materials;        // IPLMaterial*
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLSimulationSettings
    {
        public int flags;               // IPLSimulationFlags
        public int sceneType;           // IPLSceneType
        public int reflectionType;      // IPLReflectionEffectType
        public int maxNumOcclusionSamples;
        public int maxNumRays;
        public int numDiffuseSamples;
        public float maxDuration;
        public int maxOrder;
        public int maxNumSources;
        public int numThreads;
        public int rayBatchSize;
        public int numVisSamples;
        public int samplingRate;
        public int frameSize;
        public IntPtr openCLDevice, radeonRaysDevice, tanDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLSourceSettings { public int flags; }

    // --- per-frame input model structs ---
    [StructLayout(LayoutKind.Sequential)]
    public struct IPLDistanceAttenuationModel { public int type; public float minDistance; public IntPtr callback, userData; public int dirty; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLAirAbsorptionModel { public int type; public float c0, c1, c2; public IntPtr callback, userData; public int dirty; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLDirectivity { public float dipoleWeight, dipolePower; public IntPtr callback, userData; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLSphere { public IPLVector3 center; public float radius; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLSerializedObjectSettings { public IntPtr data; public nuint size; }

    [DllImport(Lib, CallingConvention = CC)] public static extern int iplSerializedObjectCreate(IntPtr context, ref IPLSerializedObjectSettings settings, out IntPtr serializedObject);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSerializedObjectRelease(ref IntPtr serializedObject);
    [DllImport(Lib, CallingConvention = CC)] public static extern nuint iplSerializedObjectGetSize(IntPtr serializedObject);
    [DllImport(Lib, CallingConvention = CC)] public static extern IntPtr iplSerializedObjectGetData(IntPtr serializedObject);

    // Kept because IPLSimulationInputs carries one: its layout must match phonon.h 4.8.1.
    [StructLayout(LayoutKind.Sequential)]
    public struct IPLBakedDataIdentifier { public int type, variation; public IPLSphere endpointInfluence; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLSimulationInputs
    {
        public int flags;               // IPLSimulationFlags
        public int directFlags;         // IPLDirectSimulationFlags
        public IPLCoordinateSpace3 source;
        public IPLDistanceAttenuationModel distanceAttenuationModel;
        public IPLAirAbsorptionModel airAbsorptionModel;
        public IPLDirectivity directivity;
        public int occlusionType;       // IPLOcclusionType
        public float occlusionRadius;
        public int numOcclusionSamples;
        public float reverbScale0, reverbScale1, reverbScale2;
        public float hybridReverbTransitionTime, hybridReverbOverlapPercent;
        public int baked;               // stays for the layout: phonon.h has it here
        public IPLBakedDataIdentifier bakedDataIdentifier;  // stays for the layout
        public IntPtr pathingProbes;    // stays for the layout: pathing is unused here
        public float visRadius, visThreshold, visRange;     // stays for the layout
        public int pathingOrder;        // stays for the layout
        public int enableValidation, findAlternatePaths;    // stays for the layout
        public int numTransmissionRays;
        public IntPtr deviationModel;   // stays for the layout
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLSimulationSharedInputs
    {
        public IPLCoordinateSpace3 listener;
        public int numRays, numBounces;
        public float duration;
        public int order;
        public float irradianceMinDistance;
        public IntPtr pathingVisCallback, pathingUserData;  // stays for the layout: pathing is unused here
    }

    // --- direct-effect output (the result we read) ---
    [StructLayout(LayoutKind.Sequential)]
    public struct IPLDirectEffectParams
    {
        public int flags;               // IPLDirectEffectFlags
        public int transmissionType;    // IPLTransmissionType
        public float distanceAttenuation;
        public float airAbsorption0, airAbsorption1, airAbsorption2;
        public float directivity;
        public float occlusion;
        public float transmission0, transmission1, transmission2;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLReflectionEffectParams
    {
        public int type;                // IPLReflectionEffectType
        public IntPtr ir;               // IPLReflectionEffectIR (handle)
        public float reverbTimes0, reverbTimes1, reverbTimes2;
        public float eq0, eq1, eq2;
        public int delay, numChannels, irSize;
        public IntPtr tanDevice;        // IPLTrueAudioNextDevice (handle)
        public int tanSlot;
    }

    // Kept because IPLSimulationOutputs carries one: its layout must match phonon.h 4.8.1.
    [StructLayout(LayoutKind.Sequential)]
    public struct IPLPathEffectParams
    {
        public float eqCoeffs0, eqCoeffs1, eqCoeffs2;
        public IntPtr shCoeffs;         // IPLfloat32* — (order+1)^2 SH coefficients of the arriving sound
        public int order;
        public int binaural;            // IPLbool
        public IntPtr hrtf;             // IPLHRTF
        public IPLCoordinateSpace3 listener;
        public int normalizeEQ;         // IPLbool
    }

    /// <summary>Output struct for iplSourceGetOutputs — full layout so direct and reflections can be read.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct IPLSimulationOutputs
    {
        public IPLDirectEffectParams direct;
        public IPLReflectionEffectParams reflections;
        public IPLPathEffectParams pathing;  // stays for the layout: pathing is unused here
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct IPLMatrix4x4 { public fixed float elements[16]; } // row-major

    // --- functions ---
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplSceneCreate(IntPtr context, ref IPLSceneSettings settings, out IntPtr scene);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSceneRelease(ref IntPtr scene);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSceneCommit(IntPtr scene);

    [DllImport(Lib, CallingConvention = CC)] public static extern int iplStaticMeshCreate(IntPtr scene, ref IPLStaticMeshSettings settings, out IntPtr staticMesh);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplStaticMeshRelease(ref IntPtr staticMesh);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplStaticMeshAdd(IntPtr staticMesh, IntPtr scene);

    // Embree, and instanced sub-scenes (phonon.h 4.8.1).
    [StructLayout(LayoutKind.Sequential)]
    public struct IPLEmbreeDeviceSettings { public int reserved; }
    [StructLayout(LayoutKind.Sequential)]
    public struct IPLInstancedMeshSettings { public IntPtr subScene; public IPLMatrix4x4 transform; }
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplEmbreeDeviceCreate(IntPtr context, ref IPLEmbreeDeviceSettings settings, out IntPtr device);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplEmbreeDeviceRelease(ref IntPtr device);
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplInstancedMeshCreate(IntPtr scene, ref IPLInstancedMeshSettings settings, out IntPtr instancedMesh);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplInstancedMeshRelease(ref IntPtr instancedMesh);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplInstancedMeshAdd(IntPtr instancedMesh, IntPtr scene);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplInstancedMeshRemove(IntPtr instancedMesh, IntPtr scene);
    /// <summary>Moves an instance within <paramref name="scene"/>; takes effect at that scene's next commit.</summary>
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplInstancedMeshUpdateTransform(IntPtr instancedMesh, IntPtr scene, IPLMatrix4x4 transform);

    [DllImport(Lib, CallingConvention = CC)] public static extern int iplSimulatorCreate(IntPtr context, ref IPLSimulationSettings settings, out IntPtr simulator);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSimulatorRelease(ref IntPtr simulator);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSimulatorSetScene(IntPtr simulator, IntPtr scene);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSimulatorSetSharedInputs(IntPtr simulator, int flags, ref IPLSimulationSharedInputs sharedInputs);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSimulatorCommit(IntPtr simulator);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSimulatorRunDirect(IntPtr simulator);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSimulatorRunReflections(IntPtr simulator);

    [DllImport(Lib, CallingConvention = CC)] public static extern int iplSourceCreate(IntPtr simulator, ref IPLSourceSettings settings, out IntPtr source);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSourceRelease(ref IntPtr source);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSourceAdd(IntPtr source, IntPtr simulator);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSourceRemove(IntPtr source, IntPtr simulator);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSourceSetInputs(IntPtr source, int flags, ref IPLSimulationInputs inputs);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSourceGetOutputs(IntPtr source, int flags, ref IPLSimulationOutputs outputs);

    // --- baked reflections, energy fields and reconstruction (phonon.h 4.8.1; --bake-tail) ---
    public const int IPL_BAKEDDATATYPE_REFLECTIONS = 0;
    public const int IPL_BAKEDDATAVARIATION_REVERB = 0;
    public const int IPL_REFLECTIONSBAKEFLAGS_BAKECONVOLUTION = 1 << 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLReflectionsBakeParams
    {
        public IntPtr scene, probeBatch;
        public int sceneType;
        public IPLBakedDataIdentifier identifier;
        public int bakeFlags;
        public int numRays, numDiffuseSamples, numBounces;
        public float simulatedDuration, savedDuration;
        public int order, numThreads, rayBatchSize;
        public float irradianceMinDistance;
        public int bakeBatchSize;
        public IntPtr openCLDevice, radeonRaysDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLEnergyFieldSettings { public float duration; public int order; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLReconstructorSettings { public float maxDuration; public int maxOrder, samplingRate; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLReconstructorInputs { public IntPtr energyField; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLReconstructorSharedInputs { public float duration; public int order; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLReconstructorOutputs { public IntPtr impulseResponse; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IPLImpulseResponseSettings { public float duration; public int order, samplingRate; }

    [DllImport(Lib, CallingConvention = CC)] public static extern int iplProbeBatchCreate(IntPtr context, out IntPtr probeBatch);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplProbeBatchRelease(ref IntPtr probeBatch);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplProbeBatchAddProbe(IntPtr probeBatch, IPLSphere probe);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplProbeBatchCommit(IntPtr probeBatch);
    [DllImport(Lib, CallingConvention = CC)] public static extern nuint iplProbeBatchGetDataSize(IntPtr probeBatch, ref IPLBakedDataIdentifier identifier);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplProbeBatchSave(IntPtr probeBatch, IntPtr serializedObject);
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplProbeBatchLoad(IntPtr context, IntPtr serializedObject, out IntPtr probeBatch);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSimulatorAddProbeBatch(IntPtr simulator, IntPtr probeBatch);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplSimulatorRemoveProbeBatch(IntPtr simulator, IntPtr probeBatch);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplReflectionsBakerBake(IntPtr context, ref IPLReflectionsBakeParams param, IntPtr progress, IntPtr userData);
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplEnergyFieldCreate(IntPtr context, ref IPLEnergyFieldSettings settings, out IntPtr energyField);
    [DllImport(Lib, CallingConvention = CC)] public static extern unsafe float* iplEnergyFieldGetData(IntPtr energyField);
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplEnergyFieldGetNumChannels(IntPtr energyField);
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplEnergyFieldGetNumBins(IntPtr energyField);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplEnergyFieldRelease(ref IntPtr energyField);
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplReconstructorCreate(IntPtr context, ref IPLReconstructorSettings settings, out IntPtr reconstructor);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplReconstructorReconstruct(IntPtr reconstructor, int numInputs,
        IPLReconstructorInputs[] inputs, ref IPLReconstructorSharedInputs shared, IPLReconstructorOutputs[] outputs);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplReconstructorRelease(ref IntPtr reconstructor);
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplImpulseResponseCreate(IntPtr context, ref IPLImpulseResponseSettings settings, out IntPtr impulseResponse);
    [DllImport(Lib, CallingConvention = CC)] public static extern unsafe float* iplImpulseResponseGetData(IntPtr impulseResponse);
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplImpulseResponseGetNumChannels(IntPtr impulseResponse);
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplImpulseResponseGetNumSamples(IntPtr impulseResponse);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplImpulseResponseRelease(ref IntPtr impulseResponse);

    // reflections: the convolution effect that plays a sound through a simulated impulse response
    [StructLayout(LayoutKind.Sequential)]
    public struct IPLReflectionEffectSettings { public int type; public int irSize; public int numChannels; }
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplReflectionEffectCreate(IntPtr context, ref IPLAudioSettings audioSettings, ref IPLReflectionEffectSettings effectSettings, out IntPtr effect);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplReflectionEffectRelease(ref IntPtr effect);
    [DllImport(Lib, CallingConvention = CC)] public static extern void iplReflectionEffectReset(IntPtr effect);
    [DllImport(Lib, CallingConvention = CC)] public static extern int iplReflectionEffectApply(IntPtr effect, ref IPLReflectionEffectParams effectParams, ref IPLAudioBuffer inBuf, ref IPLAudioBuffer outBuf, IntPtr mixer);
}
