namespace OpenFPS.Sound.Core;

/// <summary>
/// The lab's levers on one audio world: A/Bs against what the game did before, and probes that put a click
/// where a delay can be measured. Nothing in the game sets one; a new one is the game. The mixer holds it
/// (FmodAudioProvider.Lab) and hands it to what it makes (its traced places, its stages, its voices), and an
/// acoustic worker has one (AsyncAcousticWorker.Lab), so an instrument that turns a lever on its own world
/// reaches no other. An instrument that makes a synth itself (an engine, running water) hands it its own.
/// </summary>
public sealed class LabLevers
{
    /// <summary>What the traced places' simulator produces (TracedReverb), as Steam Audio's reflection effect
    /// type: null is the game's, HYBRID (the convolution IR and the reverb times); CONVOLUTION the IR alone.</summary>
    public int? TracedSimulation { get; init; }

    /// <summary>Play each trace's own samples, as before SmoothTail (TracedReverb).</summary>
    public bool RawTail { get; set; }

    /// <summary>The late part as one channel through the velvet branches, as before DiffuseLate (TracedReverb).</summary>
    public bool OneChannelLate { get; set; }

    /// <summary>The latency probe: past zero, every trace publishes instead one click this many seconds into the
    /// response, from one direction, and nothing else (TracedReverb). Where it lands in a capture against the
    /// dry sound is what the bus path adds.</summary>
    public float ProbeSeconds { get; set; }

    /// <summary>The other rooms' traced reverb stages and the traced echo rigs run on a worker thread, a block (21.3 ms)
    /// behind (TailWorkers.OffMixRest): null is the environment's (OPENFPS_OFFMIX_REST=0 turns it off), true or
    /// false for this world only, for an A/B in one process. Read when a stage or a rig is made.</summary>
    public bool? OffMixRest { get; set; }

    /// <summary>The traced echoes' ambisonic order (TracedEchoes): 1 is the game's, 2 resolves each reflection's
    /// direction finer, at more than twice the convolution's cost (nine channels for four).</summary>
    public int EchoOrder { get; set; } = 1;

    /// <summary>The traced tail from 50 ms, as before the placed copies (SmoothTail.FromFiftyMs).</summary>
    public bool TailFromFiftyMs { get; set; }

    /// <summary>No wait at the traced stage's input, as before 2026-10-03 (TracedReverbDsp.StagePreDelay).</summary>
    public bool NoPreDelay { get; set; }

    /// <summary>The ears' velvet on the late field, as before (DiffuseTail).</summary>
    public bool LateEarVelvet { get; set; }

    /// <summary>A click in an engine's voice and its negative in the exhaust's tap, to line the two up
    /// (EngineVoiceState.LabAlignProbe).</summary>
    public bool EngineAlignProbe { get; set; }

    /// <summary>Called with a hob's synth as its voice is made (StoveVoiceState), to drive it by hand.</summary>
    public Action<Stove.GasHobSynth>? StoveCreated { get; set; }

    /// <summary>Record where each simulated path came from (AsyncAcousticWorker.Provenance).</summary>
    public bool TraceProvenance { get; set; }

    /// <summary>Keep a route's answers after its graph is replaced, as before (RouteAnswers).</summary>
    public bool RetainSupersededRoutes { get; set; }

    /// <summary>The acoustic worker never starts Steam Audio: the hand-rolled tracer answers, as with
    /// OPENFPS_STEAMAUDIO_SIM=0 but for this world only (AsyncAcousticWorker). Once a process has loaded the
    /// library (the opt-in Steam Audio tests), every worker in it would start Steam Audio without this.</summary>
    public bool WithoutSteamAudio { get; set; }

    /// <summary>An engine's diesel combustion without the ignition delay and the chamber modes, for an A/B against
    /// the full model (EngineSynth; `legacydiesel` on any vehicle render command).</summary>
    public bool LegacyDiesel { get; set; }

    /// <summary>The valvetrain's impact grows in proportion to the crank's speed from the engine's idle, as a cam
    /// ramp's seating speed does, instead of rising 40 % to 3,000 rpm and stopping (EngineSynth; stage 3c).</summary>
    public bool ImpactSpeed { get; set; }

    /// <summary>The gas gives its heat to the cylinder walls by Woschni's correlation, so a thin, slow charge loses
    /// a larger share of its fuel's energy; the heat scale is calibrated again so full load stays (EngineSynth; stage 3c).</summary>
    public bool WallHeat { get; set; } = true;

    /// <summary>A muffler's losses act where they physically do: a partition is a resistance to the flow through it, rising
    /// with the flow as an orifice's does, so it takes little at idle and nothing from the still pressure in a can; the
    /// packing takes only above its corner. Off, both are a flat gain on every wave at every frequency, which took 14 dB(A)
    /// of a diesel's 33 at idle (ExhaustNetwork; docs/EXHAUST_CARDS.md). On in the game by Cody's ear (2026-12-03);
    /// LAB_MUFFLER=0 turns it off in the lab.</summary>
    public bool MufflerLossLaw { get; set; } = true;

    /// <summary>A packed muffler's core is a lined duct (PackedCore): the can's volume behind the perforate slows the wave
    /// in it and lowers its impedance below the packing's corner, and the packing's loss and corner come from a measured
    /// glass fibre's flow resistivity and the can's depth, not from the spec's Absorption figure. Off, the core is a plain
    /// pipe at its bore (ExhaustNetwork; docs/EXHAUST_CARDS.md section 34). On in the game by Cody's ear (2026-12-03);
    /// LAB_PACKED=0 turns it off in the lab.</summary>
    public bool PackedCoreLaw { get; set; } = true;

    /// <summary>The engine bay is a small room with holes in it, per band (BayCompartment): its liners take the clatter's
    /// top, its openings and the bonnet's mass law let the low body out, and what leaves rings at the bay's own decay. Off,
    /// one flat share leaves as a clean copy (VehicleProfile.EngineBayLeakage). On in the game by Cody's ear (2026-12-03);
    /// LAB_BAY=0 turns it off in the lab.</summary>
    public bool BayCompartmentLaw { get; set; } = true;

    /// <summary>The tailpipe's mean flow takes its share of the reflection only below Strouhal ka/M = 1, where the shed
    /// vortices can absorb a wave, and leaves the higher orders reflected as without flow (OpenEnd; Peters et al. 1993).
    /// Off, the share is taken at every frequency. It moves the radiation under 1 dB (docs/EXHAUST_CARDS.md section 36).
    /// On in the game with the other two (2026-12-03); LAB_ENDST=0 turns it off in the lab.</summary>
    public bool EndStrouhalLaw { get; set; } = true;

    /// <summary>With MufflerLossLaw on, the packing's flat loss is kept and only the partitions move (the lab's split of the
    /// two; LAB_MUFFLER=baffle).</summary>
    public bool KeepPackingFlat { get; set; }

    /// <summary>A turbine passes the engine's pulses as measured turbines do, losing about 1.5 dB below its housing's corner,
    /// where off it halves every low wave (6 dB) on an unsourced figure (ExhaustNetwork; docs/EXHAUST_CARDS.md). On in the
    /// game by Cody's ear (2026-12-03); LAB_TURBINE=0 turns it off in the lab.</summary>
    public bool TurbineLossMeasured { get; set; } = true;

    /// <summary>The gas's burnt share is kept honestly through the overlap: only what burned is exhaust, reversion from the
    /// header comes back burnt only as far as what went out was, and exhaust pushed up the runners reaches the plenum and
    /// returns with the next charges instead of turning into clean air (EngineSynth; docs/ENGINE_TUNE.md). Off, a big cam
    /// burns several times the air its plate passes; on, the long-overlap presets meet the combustion's dilution limit,
    /// which stage 5 takes up. The engine-tune renders were made with it on. On in the game since Cody approved it by ear (2026-12-01: "all of the switches I've liked can be turned on"); LAB_BALANCE=0 leaves it out in the lab.</summary>
    public bool BurntGasBalance { get; set; } = true;

    /// <summary>Friction from the engine's parts by the Patton, Nitschke and Heywood correlation as updated by
    /// Sandoval and Heywood, instead of the preset's fitted constant and rise (FrictionFromParts; docs/ENGINE_TUNE.md
    /// stage 2). The heat scale is calibrated again so full load stays. On in the game since Cody approved it by ear (2026-12-01: "all of the switches I've liked can be turned on"); LAB_FRICTION=0 leaves it out in the lab.</summary>
    public bool FrictionFromParts { get; set; } = true;

    /// <summary>The heat released comes from the trapped fuel's lower heating value times its combustion efficiency, and the
    /// gas's specific heat rises with temperature (CombustionGas), instead of the preset's fitted heat scale and constant cv
    /// (docs/ENGINE_TUNE.md stage 3). CalibrateHeat is not used. On in the game since Cody approved it by ear (2026-12-01: "all of the switches I've liked can be turned on"); LAB_HEAT=0 leaves it out in the lab.</summary>
    public bool HeatFromFuel { get; set; } = true;

    /// <summary>The spark and the petrol mixture come from a virtual dyno's maps, built from the engine's own closed cycle
    /// and cached per engine, instead of the spark law (VirtualDyno; docs/ENGINE_TUNE.md stage 4). The idle air is sized
    /// from the dyno's idle manifold pressure and the governor still holds the preset's idle speed. On in the game since Cody approved it by ear (2026-12-01: "all of the switches I've liked can be turned on"); LAB_DYNO=0 leaves it out in the lab.</summary>
    public bool VirtualDyno { get; set; } = true;

    /// <summary>The block's low path radiates what a force-driven block radiates (EngineSynth.AccelPathCoefficients): the velocity of
    /// its first mode times the square root of the radiation efficiency of a compact source going non-compact, instead of the
    /// pressure through a 180 Hz pole (stage 3e, round three). w^2 under ka = 1, w to the mode, 1/w above.</summary>
    public bool BlockAcceleration { get; set; }

    /// <summary>With BlockAcceleration, take round one's path (the summed pressure's second difference through a 180 Hz pole) instead of the chain. Env LAB_ACCEL=r1.</summary>
    public bool AccelRoundOne { get; set; }

    /// <summary>The pistons' reciprocating inertia force (slider-crank, m_rec from the bore) joins the gas force in the block's low signal (EngineSynth; stage 3e round four). Env LAB_INERTIA.</summary>
    public bool Inertia { get; set; }

    /// <summary>Each piston moves sideways across its skirt clearance under the side thrust and strikes the liner at the speed that
    /// gives; the strike's impulse rings the block's structure in its own path (EngineSynth.SlapStep; docs/ENGINE_MECHANICAL_SOURCES.md,
    /// stage 1). Env LAB_SLAP.</summary>
    public bool PistonSlap { get; set; }

    /// <summary>With PistonSlap, the scale the block's other parts (knock, thud, valves, whine) are given so the block at the
    /// engine's own idle, no load, is the level that was approved: sqrt(1 - slap power / block power) found by the instrument
    /// (LoadSweepSpike.SlapKeepFor). One number per engine, taken from its own idle; 1 leaves them.</summary>
    public float SlapKeep { get; set; } = 1f;

    /// <summary>The loss factor of the block's first mode for that path (1 / Q); 0 takes EngineSynth.DefaultBlockLossFactor. Env LAB_ETA.</summary>
    public float BlockLossFactor { get; set; }

    /// <summary>The scale from pascals per second squared to the thud's old units, found by the instrument as the engine's
    /// own idle, no load: sqrt(sum of the old thud squared / sum of the acceleration squared) from <see cref="EngineTaps.ThudRef"/>
    /// and <see cref="EngineTaps.ThudAcc"/>, so the thud at idle is the level that was approved.</summary>
    public float AccelAnchor { get; set; }

    /// <summary>Every valve of an engine shut for the pipes, so the network can be tested on its own (EngineSynth).</summary>
    public bool RigidValves { get; set; }

    /// <summary>Mean-square sums of what an engine's exhaust network and block carry at each stage, kept while an
    /// instrument runs it (EngineTaps; `--engine-taps`). Null in the game: nothing is summed.</summary>
    public EngineTaps? Taps { get; set; }

    /// <summary>One tailpipe heard on its own (its branch's index), scaled up by the branch count so the level is
    /// comparable (EngineSynth's exhaust; `pipe=`); -1 is every pipe.</summary>
    public int SoloTailpipe { get; set; } = -1;

    /// <summary>Every place of every running water source plays white noise instead of its water, 0.1 Pa rms at a
    /// metre, so what the game's path does to a source can be told from what the water does (RunningWaterSynth).</summary>
    public bool WaterAsNoise { get; set; }

    /// <summary>How much replaced geometry a tile scene pair may hold, as a share of the triangles it traces, before
    /// it is made afresh (TileSceneSet); 0 makes it afresh whenever it holds anything replaced.</summary>
    public double TileRecycleShare { get; set; } = 1.0;

    /// <summary>
    /// The ear, the trees, the flames and the loose litter read the moving air (docs/PHYSICS_BOUNDARY.md
    /// 18.20): the weather plus the bodies near the listeners, sheltered. Off by default, so nothing a
    /// player hears moves until Cody has heard the renders; OPENFPS_MOVING_AIR=1 turns it on in the game
    /// and the lab's --moving-air instrument sets it on its own world.
    /// </summary>
    public bool MovingAir { get; set; }

    /// <summary>Every vehicle near the listener is its body shell in the acoustic scene (VehicleShells,
    /// docs/PHYSICS_BOUNDARY.md 18.15): it stands between a listener and what is behind it, its own sources come
    /// out of it, and a cab hears the street through its glass. Off, the Maekawa barrier and the cabin walls do
    /// those. On since Cody approved it (2026-12-05); OPENFPS_VEHICLE_SHELLS=0 turns it off for the game.</summary>
    public bool VehicleShells { get; set; } = true;

    /// <summary>The rain on the roof of the vehicle you ride in left in the world rather than riding with your head,
    /// to tell what riding with it does (RainField).</summary>
    public bool RainRoofInTheWorld { get; set; }

    /// <summary>The binaural pool first come, first served, as before 2026-10-17 (BinauralStages): a voice refused only
    /// when no stage is left, every reverb bus holding a head for its life.</summary>
    public bool FirstComeStages { get; set; }

    /// <summary>Every voice stopped outright, as before 2026-10-17 (FmodAudioProvider.StopSound): a step in its
    /// waveform where it ended, rather than the budget's fade.</summary>
    public bool HardStops { get; set; }

    /// <summary>A scripted Driver's Braking order stands on the pedal to the tyres' limit instead of asking
    /// its own 0.7 of the old 7.5 m/s² (VehicleSpike --hard-stop). Never set in a game.</summary>
    public bool FullBrake { get; set; }

    /// <summary>The pipe's gas temperature is scaled by the share of the charges that burned (docs/EXHAUST_CARDS.md,
    /// Overrun): a cylinder that missed heated nothing. Off, the work alone sets it (LAB_BURNHEAT).</summary>
    public bool BurnHeatsPipe { get; set; }

    /// <summary>The engine computer shuts the injectors off on overrun (docs/EXHAUST_CARDS.md, Fuel cut on overrun):
    /// pedal shut and the speed above idle plus a margin, for a short delay; fuel returns near idle. On in the game since Cody approved it by ear (2026-12-01: "all of the switches I've liked can be turned on"); LAB_FUELCUT=0 leaves it out in the lab.</summary>
    public bool FuelCut { get; set; } = true;

    /// <summary>Rolling noise in CNOSSOS-EU's octave bands, each at its own speed law for the vehicle's category and the
    /// road's surface correction (RollingOctaves, docs/VEHICLE_PARTS.md stage 1), instead of one low-passed roar under
    /// one speed law with the tread's pure tone on top. On by default since Cody approved it by ear (2026-11-30);
    /// LAB_ROLL=0 plays the old roar.</summary>
    public bool RollingByOctave { get; set; } = true;

    /// <summary>The share of the rolling power the tread's blocks make, against the road's texture, with
    /// <see cref="RollingByOctave"/>: a pulse at each block edge in the octave bands (TreadPitches, docs/VEHICLE_PARTS.md
    /// stage 1). No source gives the share, so it is Cody's ear: 0.3 in the patent's sequence, approved 2026-11-30;
    /// LAB_TREAD=0 leaves it out.</summary>
    public float TreadShare { get; set; } = 0.3f;

    /// <summary>With <see cref="TreadShare"/>, every block one length instead of the tyre's sequence: the game's old
    /// evenly spaced tread, for comparison.</summary>
    public bool TreadUniform { get; set; }

    /// <summary>Each tyre's air cavity rings on what its wheel carries into the cabin: two peaks near 200 Hz that
    /// part with speed (TyreCavity, docs/VEHICLE_PARTS.md stage 1). On in the game since Cody approved it from renders
    /// on 2026-11-30; off, the cabin hears the tyres without it (LAB_CAVITY=0).</summary>
    public bool CavityRing { get; set; } = true;

    /// <summary>A wheel over a crossing's rail is struck as its tyre envelops the rail (TyreEnvelope, docs/VEHICLE_PARTS.md
    /// stage 1): how hard from the steepest climb the tread is given, how long from the climb's length, each tyre its own
    /// size, pressure and load, and a rail crossed at an angle gentler than one crossed square. On in the game since Cody
    /// approved it from renders on 2026-11-30; off, every tyre meets a 6 mm step the same way (LAB_ENVELOPE=0).</summary>
    public bool RoadEnvelope { get; set; } = true;

    /// <summary>The car door is the mechanism made of parts (CarDoorMechanism, docs/VEHICLE_PARTS.md stage 5), the economy car's
    /// parts standing in for every car until the other builds exist; off, the approved door fitted to one recording (CarDoor).
    /// On in the game since Cody approved it from renders on 2026-12-01 (--car-door-world mech=0 plays the old door).</summary>
    public bool CarDoorMechanism { get; set; } = true;

    /// <summary>A wheel over a sewer cover set below the road is struck as its tyre climbs out over the far rim
    /// (SewerCovers, docs/VEHICLE_PARTS.md stage 1). On in the game since Cody approved it from renders on 2026-12-01;
    /// LAB_COVERS=0 leaves the covers out in the lab.</summary>
    public bool SewerCovers { get; set; } = true;

    /// <summary>A wheel over a concrete road's slab joint is struck as its tyre climbs out of the sealant's recess onto
    /// the far slab, faulted as the Rockdale survey measured (SlabJoints, docs/VEHICLE_PARTS.md stage 1): no steel, so
    /// no ring. On in the game since Cody approved it from renders on 2026-12-01, the cabin's thump through the hub
    /// with it (WheelStrikes.HubLift); LAB_JOINTS=0 leaves the joints out in the lab.</summary>
    public bool SlabJoints { get; set; } = true;

    /// <summary>The engine drives its alternator: the electrical load of the machine (EngineProfile.ElectricalLoadW) over
    /// the alternator's efficiency at its speed, as a torque at the crank on top of the friction (docs/EXHAUST_CARDS.md,
    /// The idle's body). Off, the crank carries only friction and the cylinders' pumping. On in the game since Cody approved it by ear (2026-12-01: "all of the switches I've liked can be turned on"); LAB_ACCESSORIES=0 leaves it out in the lab.</summary>
    public bool Accessories { get; set; } = true;

    /// <summary>While the valves are open the gas gives its heat to the walls at Woschni's gas-exchange velocity (6.18 times the
    /// mean piston speed, no combustion term), so the exhaust kept in the clearance at top dead centre is the cooler, denser gas a
    /// real engine keeps and the idle's residual follows the Fox, Cheng and Heywood card (EngineSynth; docs/EXHAUST_CARDS.md,
    /// "The idle's charge and its ticking"). Env LAB_GASHEAT.</summary>
    public bool GasExchangeHeat { get; set; }

    /// <summary>The block's low-frequency body as a path of its own, on top of the approved thud (EngineSynth.BodyStep; docs/EXHAUST_CARDS.md
    /// section 19). Env LAB_BODY.</summary>
    public bool BlockBody { get; set; }

    /// <summary>With BlockBody, which drive: 0 the cylinders' force through the block's structure and radiation at an absolute scale
    /// (the block's mass, size and mode; no anchor), 1 the crank's reaction torque rocking the block (an upper bound, with the efficiency
    /// of a pulsating source). Env LAB_BODY=force or roll.</summary>
    public int BlockBodyDrive { get; set; }

    /// <summary>The engine computer's torque reserve: at the lightest loads the spark is held near 8 degrees BTDC and the map's spark
    /// comes back as the fuel per litre per cycle rises from 9.7 to 11.3 mg, one law for every spark engine (EngineSynth.SparkAngle;
    /// docs/EXHAUST_CARDS.md section 20). Off, the spark is the map's alone. On in the game since Cody approved it by ear (2026-12-01: "all of the switches I've liked can be turned on"); LAB_SPARK=0 leaves it out in the lab.</summary>
    public bool SparkReserve { get; set; } = true;

    /// <summary>A spark-ignition block radiates its cylinders' pressure through a published structure attenuation: the summed gauge
    /// pressure's second time derivative at the level of Stoffels' five aluminium four-cylinder blocks (Cambridge PhD 2007, Fig. 3.51),
    /// at an absolute level in pascals at a metre instead of the old thud's, outside the block's anchor (EngineSynth.PressureRadiation;
    /// docs/EXHAUST_CARDS.md section 22). Diesels keep the old thud. Env LAB_BLOCKP. The sibling of BlockAcceleration: it replaces the
    /// thud, so setting both is the same as setting this alone.</summary>
    public bool BlockFromPressure { get; set; }

    /// <summary>The moving parts' inertia and the gas torque shake the engine on its mounts, and the force the mounts give the body radiates from a steel
    /// sheet (EngineSynth.ChainStep, BodyChain; docs/EXHAUST_CARDS.md section 23). Adds a pressure at a metre to the block's output, outside its anchor.
    /// Env LAB_CHAIN.</summary>
    public bool InertiaChain { get; set; }

    /// <summary>With InertiaChain, which drives: bit 1 the crank's net torque (gas, friction, load), bit 2 the pistons' inertia torque and shaking force; 3 both. Env LAB_CHAIN=gas|inertia (default both).</summary>
    public int InertiaChainParts { get; set; } = 3;

    /// <summary>With InertiaChain, the body as a statistical energy balance instead of one thin sheet: the force goes into the body through an
    /// attachment whose mobility follows the isolation rule, the power spreads over the whole body-in-white and radiates from its panels
    /// (BodyChain.Shell; docs/EXHAUST_CARDS.md section 24). Env LAB_CHAIN=body.</summary>
    public bool InertiaChainBody { get; set; }

    /// <summary>With InertiaChainBody, the old thud (the 180 Hz gauge pressure tap) is silenced, so the chain is the engine's only low body.
    /// Env LAB_CHAIN=body-nothud.</summary>
    public bool InertiaChainNoThud { get; set; }

    /// <summary>The car the chain's body is sized from (curb mass in kg, outside length, width and height in metres); zero takes a compact
    /// car (1200 kg, 4.2 by 1.75 by 1.45 m). Set from the vehicle by the instruments (CarFrontSpike.ApplyEnv).</summary>
    public float ChainCarMassKg { get; set; }
    public float ChainCarLengthM { get; set; }
    public float ChainCarWidthM { get; set; }
    public float ChainCarHeightM { get; set; }

    /// <summary>Cycle-to-cycle variation of a petrol charge from its own state: the flame's speed falls with the residual (Rhodes and Keck), the
    /// burn's length and so its phasing vary by the kernel's spread over that speed, and the heat released varies by 2 % uncorrelated. Replaces
    /// the shared walk and the bare constants of DecideCharge (EngineSynth.CycleVariation; docs/EXHAUST_CARDS.md section 26). Env LAB_CYCLEVAR.</summary>
    public bool CycleVariation { get; set; }

    /// <summary>A petrol burn's length from the cylinder's own gas at the spark, by Hires, Tabaczynski and Novak's law, with no cliff on the
    /// charge: a charge fails only where the flame cannot run (EngineSynth.CycleVariation; docs/EXHAUST_CARDS.md section 29). Implies
    /// CycleVariation. On in the game since Cody approved it by ear (2026-12-01: "all of the switches I've liked can be turned on"); LAB_FLAME=0 leaves it out in the lab.</summary>
    public bool FlameLaw { get; set; } = true;

    /// <summary>With FlameLaw, the burnt gas slows the laminar flame (Rhodes and Keck, as Heywood 1988 gives it) but the eddies add
    /// Damkohler's turbulent speed, S_T = S_L + u', with u' = S_p/2 from the turbulence intensity at TDC that scales with mean piston
    /// speed (Heywood 1988, Fig. 8-11). The eddies' share grows as the laminar flame is diluted, (1 - S_L/S_L0), so the flame survives
    /// the residual a real idle carries and the undiluted burn is unchanged. On in the game since Cody approved it by ear (2026-12-01: "all of the switches I've liked can be turned on"); LAB_TURBULENT=0 leaves it out in the lab.</summary>
    public bool TurbulentFlame { get; set; } = true;

    /// <summary>The starter as a circuit: the battery and cables behind a DC motor fitted to its bench tests, so the cranking speed,
    /// the current and the whine come out of the engine's own starter (EngineProfile.Starting), and the starter is let go by a
    /// driver's reaction or the engine computer, not by a constant (EngineSynth.Starting.cs; docs/STARTERS_AND_FUEL.md). On in the game since Cody approved it by ear (2026-12-01: "all of the switches I've liked can be turned on"); LAB_STARTER=0 leaves it out in the lab.</summary>
    public bool Starter { get; set; } = true;

    /// <summary>A carburetted engine's fuel from its carburettor's circuits (EngineProfile.Carburettor), through a wetted manifold,
    /// with a distributor's spark from the first revolution, no idle spark trim and no overrun cut (EngineSynth.Carburettor.cs;
    /// docs/STARTERS_AND_FUEL.md). An engine with no carburettor fitted is unchanged. Env LAB_CARB. Off in the game until the
    /// game's driver can pull a carburetted car away (docs/STARTERS_AND_FUEL.md, "The launch holds it off").</summary>
    public bool Carburettor { get; set; }

    /// <summary>With the carburettor, the idle air from a fixed screw rather than the idle controller, so the engine's own balance
    /// decides its idle speed. Env LAB_SCREW.</summary>
    public bool IdleScrew { get; set; }

    /// <summary>With the carburettor, each circuit's fuel is spray only where the air at its outlet breaks the liquid up, by the gas
    /// Weber number's breakup regimes, and the rest joins the wall film as liquid (Carburettor.Update; docs/STARTERS_AND_FUEL.md).
    /// Off, every circuit's fuel follows the plate's share as before. Env LAB_BREAKUP.</summary>
    public bool FuelBreakup { get; set; }

    /// <summary>The idle is held by a plant-derived controller instead of the preset's one gain: air feedforward from
    /// the loads the engine knows, a slow gain-scheduled air loop and a fast spark loop holding a reserve below best
    /// torque (EngineSynth.IdleControl; docs/ENGINE_TUNE.md stage 5c). The gains come from the engine's own inertia,
    /// manifold fill and torque per unit air and per degree of spark, so no gain is fitted per preset. Env LAB_IDLECTL.</summary>
    public bool IdleControl { get; set; }

    /// <summary>A fixed spark, degrees before TDC, for a dyno engine whose spark the test held (the Intek's magneto, 19); 0 leaves the map's. Env LAB_SPARKFIX.</summary>
    public float FixedSparkBtdc { get; set; }

    /// <summary>The flame law's constant and its exponent on the laminar speed, for fitting; 0 leaves the built-in ones. Env LAB_FLAMEK, LAB_FLAMEE.</summary>
    public float FlameConstant { get; set; }
    public float FlameSpeedPower { get; set; }
}

/// <summary>
/// Where an engine's sound is made, stage by stage, as running sums of squares: the exhaust network from the
/// valves to the open end, the intake, and the block's mechanisms. Written by EngineSynth and ExhaustNetwork
/// only while <see cref="LabLevers.Taps"/> is set, so the game pays nothing. The exhaust stages up to the open
/// end are the wave arriving at that point of a branch, pascals in the pipe, not pressure at a metre: they are
/// for telling which stage a change of load acts on, not for a level at the ear.
/// </summary>
public sealed class EngineTaps
{
    /// <summary>Samples summed since <see cref="Clear"/>.</summary>
    public long Samples;
    public double Port, Merge, BeforeMuffler, AfterMuffler, Direct, Jet, Shell, Intake, IntakeRaw, Knock, Thud, Valves, Whine, Block;
    public double Charge, Load;
    /// <summary>Sums of squares of the old thud and of the acceleration signal before the anchor (BlockAcceleration), for calibrating.</summary>
    public double ThudRef, ThudAcc;
    /// <summary>The largest gas force and reciprocating inertia force of one piston since Clear, newtons; slap reversals counted.</summary>
    public double GasPeakN, InertiaPeakN, SlapHits;
    /// <summary>The piston slap path's sum of squares (pascals at a metre), the strikes' speeds summed and largest (m/s) and their impulses summed (N s) since Clear.</summary>
    public double Slap, SlapV, SlapVMax, SlapJ;

    // The cylinders' own state, summed while an instrument runs the engine (`--load-sweep`). Sums and counts, so the
    // instrument divides: the work over a stroke group (J, gauge pressure over the volume change), the crank angle
    // turned, and per event the pressure at exhaust opening, the peak pressure and its steepest rise, the charge
    // trapped at intake closing, its burnt fraction, the burn's quality and the heat it will release.
    public double WorkGross, WorkPump, Degrees, Pedal, PlateAir;
    /// <summary>The body path's sum of squares (pascals at a metre; LabLevers.BlockBody).</summary>
    public double Body;
    /// <summary>The inertia chain's sum of squares (pascals at a metre; LabLevers.InertiaChain) and of the force the mounts give the body (N).</summary>
    public double Chain, ChainForce;
    /// <summary>The chain's torque on the roll mode, split: sums of net squared (the crank's net torque), the inertia torque squared and their product.</summary>
    public double ChainTorqueNet, ChainTorqueIn, ChainTorqueCross;
    /// <summary>At exhaust opening, summed over events: the gas's temperature, its mass, its internal energy and the burnt (residual plus last cycle's) part of it.</summary>
    public double EvoTemp, EvoMass, EvoBurnt, EvoJ;
    public double EvoBar, EvoCount, PeakBar, PeakRise, PeakCount, Trapped, TrappedCount, Residual, Quality, HeatJ, Misfires, FuelKg;
    /// <summary>The first cylinder's exhaust port sample by sample while its valve is open: port pressure (Pa above the
    /// atmosphere), mass flow out (kg/s) and cylinder pressure (Pa); null unless the lab asks. And the samples, over every
    /// cylinder, whose flow the pipe's cap held.</summary>
    public List<float>[]? FirstPort;
    public double PortCapped, PortOpen;
    /// <summary>At the charge decisions, the trapped gas's internal energy (J) and the heat given to the walls (J), summed over events.</summary>
    public double IvcJ, WallJ;
    /// <summary>The energy the cylinder's temperature clamp at 200 or 3200 K takes out of (positive) or gives to (negative) the gas, summed over events.</summary>
    public double ClampJ;
    /// <summary>The enthalpy the rings let past to the crankcase, summed over events (J).</summary>
    public double RingJ;
    /// <summary>The enthalpy leaving the cylinder through each valve and entering it by reversion, summed over events (J): exhaust out (HoutE) and back in (HinE), intake out (HoutI) and in (HinI).</summary>
    public double HoutE, HinE, HoutI, HinI;
    /// <summary>The fresh (unburnt) mass trapped at the charge decisions and the mass that came through the throttle, kg: at a steady
    /// speed the two are equal, as nothing else lets air in.</summary>
    public double FreshKg, ThrottleKg;
    /// <summary>At the petrol charge decisions, summed: the spark (degrees after TDC), the burn's length (degrees), the pressure at intake closing (Pa), and the
    /// gas at the spark as the flame law takes it, compressed from intake closing at n = 1.3 (bar, K).</summary>
    public double SparkDeg, BurnDeg, PIvc, PSparkBar, TSpark;
    /// <summary>Where a charge's burnt gas comes from, summed: the cylinder's burnt fraction when the exhaust valve closes and its
    /// count, the plenum's burnt fraction at each charge decision, and the mass the intake valves passed each way (kg).</summary>
    public double EvcBurnt, EvcCount, PlenumBurnt, IntakeDrawKg, IntakeRevertKg, ExhaustRevertKg;
    /// <summary>Per cylinder: the highest pressure and the steepest rise (bar per crank degree) since its cycle began.</summary>
    public float[] CylPeak = Array.Empty<float>(), CylRise = Array.Empty<float>();
    /// <summary>Cylinder 0 only, summed per crank degree of the cycle: pressure (Pa), gas temperature (K) and how many samples (`--idle-trace`), and the crank angle at which exhaust opening was seen, summed.</summary>
    public double[] TraceP = new double[1440], TraceT = new double[1440], TraceN = new double[1440];
    public double EvoPhase;

    /// <summary>One completed cycle of one cylinder (`--cycle-card`): net indicated pressure over the whole cycle, bar, the peak cylinder pressure, bar,
    /// the crank angle of that peak, degrees after firing TDC, and the pressure when the exhaust valve opened, bar.</summary>
    public readonly record struct CycleRecord(int Cyl, float ImepBar, float PeakBar, float PeakAt, float EvoBar);
    /// <summary>Every cycle completed since <see cref="Clear"/>, in the order the cylinders finished them; null outside `--cycle-card`.</summary>
    public List<CycleRecord>? Cycles;
    /// <summary>Per cylinder, since its cycle began: the work (J), the peak pressure's angle and the pressure at exhaust opening.</summary>
    public float[] CylWork = Array.Empty<float>(), CylPeakAt = Array.Empty<float>(), CylEvo = Array.Empty<float>();

    public void Clear()
    {
        Samples = 0;
        Port = Merge = BeforeMuffler = AfterMuffler = Direct = Jet = Shell = Intake = IntakeRaw = Knock = Thud = Valves = Whine = Block = 0;
        Charge = Load = 0;
        ThudRef = ThudAcc = 0;
        GasPeakN = InertiaPeakN = SlapHits = 0;
        Slap = SlapV = SlapVMax = SlapJ = 0;
        Body = 0; Chain = ChainForce = 0; ChainTorqueNet = ChainTorqueIn = ChainTorqueCross = 0;
        WorkGross = WorkPump = Degrees = Pedal = PlateAir = 0;
        EvoTemp = EvoMass = EvoBurnt = EvoJ = 0;
        EvoBar = EvoCount = PeakBar = PeakRise = PeakCount = Trapped = TrappedCount = Residual = Quality = HeatJ = Misfires = FuelKg = 0;
        IvcJ = WallJ = HoutE = HinE = HoutI = HinI = 0;
        ClampJ = RingJ = 0;
        FreshKg = ThrottleKg = SparkDeg = BurnDeg = PIvc = PSparkBar = TSpark = 0;
        EvcBurnt = EvcCount = PlenumBurnt = IntakeDrawKg = IntakeRevertKg = ExhaustRevertKg = 0;
        Array.Clear(CylPeak); Array.Clear(CylRise); Array.Clear(CylWork); Array.Clear(CylPeakAt); Array.Clear(CylEvo); Cycles?.Clear();
        Array.Clear(TraceP); Array.Clear(TraceT); Array.Clear(TraceN); EvoPhase = 0;
    }

    /// <summary>A sum of squares as decibels re 20 micropascals, per sample.</summary>
    public double Db(double sumSquares) => 10 * Math.Log10(Math.Max(1e-30, sumSquares / Math.Max(1, Samples)) / (2e-5 * 2e-5));

    /// <summary>When set (the lab's `--overrun-trace`), the exhaust network's stages as they pass, branch 0 for the three
    /// after the port: 0 port sum, 1 before the muffler, 2 after it, 3 the open end's direct radiation, 4 the jet.</summary>
    public List<float>[]? Trace;

    /// <summary>When set (the lab's `--pipe-split`), the exhaust valve's flow split into its three parts and each part's
    /// effect at the port and at the open end, sample by sample (see <see cref="ValveSplit"/>).</summary>
    public ValveSplit? Split;
}

/// <summary>
/// The exhaust valve's volume velocity (summed over cylinders), split by what the flow is, and what each part does
/// at the port and at the open end. Part 0 is the blowdown (out of the cylinder from exhaust opening until it first
/// reaches the port's pressure), 1 the displacement (out of the cylinder after that, the piston pushing), 2 the in-rush
/// (into the cylinder); 3 is the whole, as the engine runs it. Parts 0 to 2 are each sent alone down a copy of the
/// exhaust network, which is linear between valve and open end, so the three add to the whole. Port is the pressure
/// at the valve ends (pascals), Open the pipe's direct radiation at 1 m before the jet noise, Flow the flow (m/s of the
/// primary). Written only while an instrument holds it.
/// </summary>
public sealed class ValveSplit
{
    public const int Parts = 4;
    public readonly List<float>[] Port = Enumerable.Range(0, Parts).Select(_ => new List<float>()).ToArray();
    public readonly List<float>[] Open = Enumerable.Range(0, Parts).Select(_ => new List<float>()).ToArray();
    public readonly List<float>[] Exit = Enumerable.Range(0, Parts).Select(_ => new List<float>()).ToArray();
    public readonly List<float>[] Flow = Enumerable.Range(0, Parts).Select(_ => new List<float>()).ToArray();
}
