/// <author>
/// Justin Chan
/// </author>
/// <owner>
/// Phil Koop
/// </owner>
/// <summary>
/// Price factor model for survival probability/hazard rate - Cox, Ingersoll, Ross(CIR) process with jumps.
/// Based on:
/// Brigo, El-Bachir 2006 - Credit Derivatives Pricing with a Smile-Extended Jump Stochastic Intensity Model.
/// </summary>
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Andersen Markov Stochastic Vol process Z1(t) risk factor.
    /// </summary>
    /// <remarks>
    /// This factor is stressed and evolved explicitly by the factor model, so does not support
    /// Evolve, Stress, or DriverVol. 
    /// </remarks>
    [Serializable, System.ComponentModel.DisplayName("Hazard Rate Jump CIR Process")]
    public class HazardRateJumpCIRProcess : RiskFactor
    {
        private Action<Vector> fInitialValueCallback;

        /// <summary>
        /// Tells this risk factor how to get the t=0 values of its paths.
        /// </summary>
        public void SetInitialValueCallback(Action<Vector> initialValueCallback)
        {
            fInitialValueCallback = initialValueCallback;
        }

        /// <summary>
        /// Outputs the t=0 values of this risk factor's paths.
        /// </summary>
        public override void InitialValue(Vector vout)
        {
            fInitialValueCallback(vout);
            if (vout.MinElement() < 0.0)
                throw new AnalyticsException("Initial value for Hazard Rate Jump CIR process must not have negative elements.");
        }
    }

    /// <summary>
    /// A Poisson process that is specialized to simulating hazard rate jump arrival times.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Hazard Rate Jump Poisson Process")]
    public class HazardRateJumpPoissonProcess : PoissonProcess
    {
    }

    /// <summary>
    /// A normal draw that is specialized to providing seeds for jump arrival times.
    /// </summary>
    /// <remarks>
    /// Used for seeds for generating jump arrival times.
    /// </remarks>
    [Serializable, System.ComponentModel.DisplayName("Hazard Rate Jump Arrival Seed")]
    public class HazardRateJumpArrivalSeed : OneTimeNormalDrawProcess
    {
    }

    /// <summary>
    /// A normal draw that is specialized to providing seeds for generating brownian bridges.
    /// </summary>
    /// <remarks>
    /// Used for seeds for generating Brownian bridges.
    /// </remarks>
    [Serializable, System.ComponentModel.DisplayName("Hazard Rate Brownian Bridge Seed")]
    public class HazardRateBrownianBridgeSeed : OneTimeNormalDrawProcess
    {
    }

    /// <summary>
    /// A normal draw that is specialized to providing seeds for generating jump sizes.
    /// </summary>
    /// <remarks>
    /// Used for seeds for generating jump sizes.
    /// </remarks>
    [Serializable, System.ComponentModel.DisplayName("Hazard Rate Jump Sizes Seed")]
    public class HazardRateJumpSizeSeed : OneTimeNormalDrawProcess
    {
    }

    /// <summary>
    /// Jump CIR hazard rate model, with dynamic time grid.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Jump Cox-Ingersoll-Ross Hazard Rate Model")]
    public class JumpCIRHazardRateModel : JumpCIRHazardRateModelBase
    {
        [NonSerialized]
        protected HazardRateJumpArrivalSeed    fJumpArrivalSeed       = null;

        [NonSerialized]
        protected HazardRateJumpSizeSeed       fJumpSizeSeed          = null;

        [NonSerialized]
        protected HazardRateBrownianBridgeSeed fBrownianBridgeSeed    = null;

        /// <summary>
        /// No to assume jumps only occurs at given simulation time grid; Yes to simulate random inter-time-grid jump arrival times.
        /// </summary>
        public YesNo Use_Dynamic_Jump_Arrivals 
        {
            get
            {
                return fUseDyanmicJumpArrivals;
            }

            set
            {
                fUseDyanmicJumpArrivals = value;
            }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (JumpCIRHazardRateModel)to;

            // Properties
            obj.Use_Dynamic_Jump_Arrivals = this.Use_Dynamic_Jump_Arrivals;

            // Fields
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            base.AttachProcesses(riskFactors);

            if (JumpParametersAreSignificant() && fUseDyanmicJumpArrivals == YesNo.Yes)
            {
                fJumpArrivalSeed    = riskFactors.RegisterIdiosyncratic<HazardRateJumpArrivalSeed>(fID);
                fJumpSizeSeed       = riskFactors.RegisterIdiosyncratic<HazardRateJumpSizeSeed>(fID);
                fBrownianBridgeSeed = riskFactors.RegisterIdiosyncratic<HazardRateBrownianBridgeSeed>(fID);
            }
        }

        /// <inheritdoc />
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            // Step(0): If we don't simulate jumps, or do not use dynamic jump arrivals, use the base version of GeneratePaths(...). For path independent simulation (e.g., stratified sampling), we use the simple approach of not simulate jumps.
            bool simulateJumps = JumpParametersAreSignificant() && generator.IsPathDependant;

            if (Use_Dynamic_Jump_Arrivals == YesNo.No || !simulateJumps)
            {
                base.GeneratePaths(generator);
                return;
            }

            if (fJumpCIRProcess.AlreadyHasPath())
                return;

            CalculateCommonModelConstants();
            TimeGridIterator scenarioGrid   = generator.TimeIterator();
            VectorCurve      processJCIR    =  generator.InitialiseRiskFactorPath(fJumpCIRProcess);
            DoubleArray      requestedTimes = new DoubleArray(generator.TimeGrid.Count);

            while (scenarioGrid.Next())
                requestedTimes.Add(scenarioGrid.T);

            using (var cache = Vector.Cache(generator.PriceFactors.NumScenarios))
            {
                // Preparing and zeroing out the jump diffusion process for ease of recording; note that time zero initial value has been set.
                foreach (double t in requestedTimes)
                    if (t > 0.0)
                        processJCIR.AppendVector(t, cache.GetClear());

                if (processJCIR.Count == 0)
                {
                    return;
                }

                // Calculating the number of jumps in each simulation time interval and total number of jumps in each scenario for ease of future use.
                Vector      jumpTotals     = cache.Get();
                VectorCurve jumpsInPeriods = new VectorCurve(generator.PriceFactors.NumScenarios, VectorType.Double, VectorAllocation.AllocateFromCache(cache));
                PrepareJumpArrivalStatistics(jumpTotals, jumpsInPeriods, requestedTimes);

                // Preparing random seeds for jump arrivals, jump sizes, and Brownian bridges in a batch for convenience.
                Vector jumpArrivalSeeds    = cache.Get();
                Vector jumpSizeSeeds       = cache.Get();
                Vector brownianBridgeSeeds = cache.Get();
                fJumpArrivalSeed.Path().GetValue(jumpArrivalSeeds, 0.0);
                fJumpSizeSeed.Path().GetValue(jumpSizeSeeds, 0.0);
                fBrownianBridgeSeed.Path().GetValue(brownianBridgeSeeds, 0.0);
                
                // Discretize jump diffusion process.
                // Since jump arrivals are stochastic, the discretization time grids are scenario-dependent, so each
                // scenario needs to be handled individually.
                for (int scenarioIndex = 0; scenarioIndex < generator.PriceFactors.NumScenarios; scenarioIndex++)
                {
                    // Preparing all random sources in a batch for convenience.
                    RandomVector arrivalRandomSource, jumpSizeRandomSource, brownianBridgeRandomSource;
                    GetRandomSources(out arrivalRandomSource, out jumpSizeRandomSource, out brownianBridgeRandomSource, jumpArrivalSeeds, jumpSizeSeeds, brownianBridgeSeeds, jumpTotals, scenarioIndex);

                    // Generate jump arrivals times and determine the (scenario dependent) simulation time grid.
                    Dictionary<int, int> dynamicIndexFromRequestedIndex = new Dictionary<int, int>(); // Since requestedTimes is a subset of dynamicRandomTimes, if I = dynamicIndexFromRequestedIndex[i], then by definition dynamicRandomTimes[I] = requestedTimes[i].
                    DoubleArray          dynamicRandomTimes             = GetDynamicRandomTimes(dynamicIndexFromRequestedIndex, requestedTimes, jumpsInPeriods, jumpTotals, scenarioIndex, arrivalRandomSource);

                    // Given a Wiener process, fill in the "missing" values of the Wiener process at jump arrival times via Brownian bridge.
                    DoubleCurveFE        completedWienerProcess = CompleteWienerProcess(requestedTimes, dynamicRandomTimes, dynamicIndexFromRequestedIndex, scenarioIndex, brownianBridgeRandomSource);

                    // Given the dynamic time grid, and the "patched" Wiener process, evolve and record the jump diffusion process.
                    EvolveJumpDiffusion(processJCIR, scenarioIndex, dynamicRandomTimes, completedWienerProcess, dynamicIndexFromRequestedIndex, jumpSizeRandomSource);
                }

                for (int i = 0; i < processJCIR.X.Count; i++)
                    processJCIR.Y[i].PostLoop();
            }
        }

        /// <summary>
        /// Discount factor at time for maturity time u.
        /// </summary>
        public override void GetValue(Vector vout, double t, double u)
        {
            if (t > u)
                t = u; // if historical survival probabilities are requested, simulate only up to the date they were fixed

            vout.Assign(VectorMath.Exp(-fPriceFactor.GetVectorCurve()[u]));

            if (t <= 0.0)
                return;

            using (var cache = Vector.CacheLike(vout))
            {   
                // Note that although the JCIR process itself is guaranteed to be positive,
                // with deterministic shift (i.e., JCIR++) it's actually possible to have negative hazard rates
                // and possible to have survival probability greater than 1.0. Of course, such price factor
                // value is wrong, and this model depends on the framework's global capping mechanism of 
                // restricting outputing survival probability to at most 1.0. Hence,
                // SurvivalProbability(...) here may be greater than 1 under certain parameter settings.
                // A consequence with global capping though is that the expected value of surival probabilities
                // will no longer be the "forward" survival probability implied by current market term structure of hazard rates.
                if (fJumpCIRProcess != null && fJumpCIRProcess.Path().Count > 0)
                    SurvivalProbability(vout, t, u, cache.Get(fJumpCIRProcess.Path()[t]));
                else
                    Debug.Assert(false, "GetValue invoked unexpectedly");
            }
        } 

        #region Jump Arrival Times Simulation               

        /// <summary>
        /// Calculates the jump totals and number of jumps in each simulation period from a Poisson process.
        /// </summary>
        /// <param name="jumpTotals">The total number of jumps.</param>
        /// <param name="jumpsInPeriods">The number of jumps in each period.</param>
        /// <param name="requestedTimes">The given simulation time grid.</param>
        /// <remarks>
        /// The jump arrivals are modeled by a Poisson process, and the total number of jumps is 
        /// simply the terminal value of the Poisson process.
        /// By definition, jumpsInPeriods[i] is the number of jumps that occur during (requestedTimes[i - 1], requestedTimes[i]], i >= 1. 
        /// By convention jumpsInPeriods[0] = 0.
        /// </remarks>
        private void PrepareJumpArrivalStatistics(Vector jumpTotals, VectorCurve jumpsInPeriods, DoubleArray requestedTimes)
        {
            using (var cache = Vector.CacheLike(jumpTotals))
            {
                jumpsInPeriods.AppendVector(requestedTimes[0], 0.0);
                for (int i = 1; i < requestedTimes.Count; i++)
                {
                    Vector jumpsInPeriod = cache.Get();
                    jumpsInPeriod.Assign(fJumpPoissonProcess.Path()[requestedTimes[i]] - fJumpPoissonProcess.Path()[requestedTimes[i - 1]]);
                    jumpsInPeriods.AppendVector(requestedTimes[i], jumpsInPeriod);
                }

                double lastTime = requestedTimes[requestedTimes.Count - 1];
                jumpTotals.Assign(fJumpPoissonProcess.Path()[lastTime]);
            }
        }

        /// <summary>
        /// Given a scenario of jump arrivals and Wiener process values on requested times, fill in the values at jump arrivals via Brownian bridge.
        /// </summary>
        /// <param name="requestedTimes">The given requested times.</param>
        /// <param name="dynamicRandomTimes">The given requested times and jump arrival times.</param>
        /// <param name="dynamicIndexFromRequestedIndex">A convenient dictionary for looking up correspondence between requested time/dynamic time indices.</param>
        /// <param name="scenarioIndex">The given scenario index.</param>
        /// <param name="brownianBridgeRandomSource">A normally distributed random source for simulating Brownian bridges.</param>
        /// <returns>The patched up and completed Wiener process.</returns>
        private DoubleCurveFE CompleteWienerProcess(DoubleArray requestedTimes, DoubleArray dynamicRandomTimes, Dictionary<int, int> dynamicIndexFromRequestedIndex, int scenarioIndex, RandomVector brownianBridgeRandomSource)
        {
            VectorCurve   normalValuesCIR                = fCorrelatedNormalCIR.Normals;
            DoubleCurveFE completedWienerProcess         = new DoubleCurveFE(dynamicRandomTimes.Count);
            double        nextWienerValue                = 0.0;
            completedWienerProcess[normalValuesCIR.X[0]] = nextWienerValue; // Initial value for the complected Wiener process.

            int jumpCount = 0;
            for (int i = 1; i < requestedTimes.Count; i++)
            {
                nextWienerValue = nextWienerValue + normalValuesCIR.Y[i][scenarioIndex] * Math.Sqrt(normalValuesCIR.X[i] - normalValuesCIR.X[i - 1]);

                for (int dynamicTimeIndex = dynamicIndexFromRequestedIndex[i - 1] + 1; dynamicTimeIndex < dynamicIndexFromRequestedIndex[i]; dynamicTimeIndex++)
                {
                    double timeRatio                                             = (dynamicRandomTimes[dynamicTimeIndex] - completedWienerProcess.LastX()) / (requestedTimes[i] - completedWienerProcess.LastX());
                    double mean                                                  = completedWienerProcess.LastY() + timeRatio * (nextWienerValue - completedWienerProcess.LastY());
                    double variance                                              = timeRatio * (requestedTimes[i] - dynamicRandomTimes[dynamicTimeIndex]);
                    completedWienerProcess[dynamicRandomTimes[dynamicTimeIndex]] = mean + Math.Sqrt(variance) * brownianBridgeRandomSource.Values[jumpCount];
                    jumpCount++;
                }

                completedWienerProcess[normalValuesCIR.X[i]] = nextWienerValue;
            }

            return completedWienerProcess;
        }

        /// <summary>
        /// Calculates the (scenario-dependent) dynanmic time grid used for jump diffusion simulation/discretization.
        /// </summary>
        /// <param name="dynamicIndexFromRequestedIndex">A convenient dictionary for looking up correspondence between requested time/dynamic time indices.</param>
        /// <param name="requestedTimes">The given requested times.</param>
        /// <param name="jumpsInPeriods">The given number of jumps in each period of requested times.</param>
        /// <param name="jumpTotals">The given number of total jumps for all scenarios.</param>
        /// <param name="scenarioIndex">The given current simulation scenario index.</param>
        /// <param name="arrivalRandomSource">A uniformly distributed random source to simulate jump arrival times.</param>
        /// <returns>The (scenario-dependent) dynanmic time grid used for jump diffusion simulation/discretization.</returns>
        /// <remarks>
        /// Note that while we already know how many jumps occur in each simulation period, we still need to simulate
        /// when the jumps actually occur in the given period. Suppose there are N jumps occuring in given requested
        /// times (requestedTimes[i - 1], requestedTimes[i]], we draw N uniformly distributed numbers between requestedTimes[i - 1]
        /// and requestedTimes[i] as the jump arrival times.
        /// The returned dynamic random times is a (sorted) union of jump arrival times and requested times.
        /// </remarks>
        private DoubleArray GetDynamicRandomTimes(Dictionary<int, int> dynamicIndexFromRequestedIndex, DoubleArray requestedTimes, VectorCurve jumpsInPeriods, Vector jumpTotals, int scenarioIndex, RandomVector arrivalRandomSource)
        {
            DoubleArray dynamicRandomTimes = new DoubleArray((int)jumpTotals[scenarioIndex] + requestedTimes.Count);
            dynamicRandomTimes.Add(requestedTimes[0]);
            dynamicIndexFromRequestedIndex.Add(0, 0);

            for (int i = 1; i < requestedTimes.Count; i++)
            {
                double       dt        = requestedTimes[i] - requestedTimes[i - 1];
                int          numJumps  = (int)jumpsInPeriods.Y[i][scenarioIndex];
                List<double> jumpTimes = new List<double>();

                for (int j = 0; j < numJumps; j++)
                    jumpTimes.Add(requestedTimes[i - 1] + arrivalRandomSource.Values[j] * dt); // Jump arrivals are uniformly distributed between requestedTimes[i - 1] and requestedTimes[i].
                
                // We want dynamicRandomTimes to be sorted, so sort jumpTimes before adding them to dynamicRandomTimes.
                if (jumpTimes.Count > 1)
                    jumpTimes.Sort();

                for (int j = 0; j < numJumps; j++)
                    dynamicRandomTimes.Add(jumpTimes[j]);

                // dynamicRandomTimes is a sorted union of requested times and jump arrivals.
                dynamicRandomTimes.Add(requestedTimes[i]);
                dynamicIndexFromRequestedIndex.Add(i, dynamicRandomTimes.Count - 1);
            }
            
            return dynamicRandomTimes;
        }

        #endregion

        #region Process Evolution Discretization            

        /// <summary>
        /// Evolve the jump diffusion process for a given simulation scenario.
        /// </summary>
        /// <param name="jumpDiffusionProcess">The evolved jump diffusion process.</param>
        /// <param name="scenarioIndex">The given simulation scenario index.</param>
        /// <param name="dynamicRandomTimes">A (sorted) union of jump arrival times and requested times for the given simulation scenario.</param>
        /// <param name="completedWienerProcess">A given Wiener process on dynamicRandomTimes.</param>
        /// <param name="dynamicIndexFromRequestedIndex">A convenient dictionary for looking up correspondence between requested time/dynamic time indices.</param>
        /// <param name="jumpSizeRandomSource">A uniformly distributed random source used to simulate jump sizes.</param>
        private void EvolveJumpDiffusion(VectorCurve jumpDiffusionProcess, int scenarioIndex, DoubleArray dynamicRandomTimes, DoubleCurveFE completedWienerProcess, Dictionary<int, int> dynamicIndexFromRequestedIndex, RandomVector jumpSizeRandomSource)
        {
            double lastUnderlyingValue               = Discretization_Scheme == CIRDiscretizationScheme.Zhu ? Math.Sqrt(jumpDiffusionProcess.Y[0][scenarioIndex]) : jumpDiffusionProcess.Y[0][scenarioIndex];
            double processValue                      = 0.0;
            double underlyingValue                   = 0.0;

            int    jumpCount                         = 0;
            int    requestedTimeCount                = 1;
            int    nextRequestedTimeIndex            = dynamicIndexFromRequestedIndex[requestedTimeCount];

            // Iteratively integrate from dynamicRandomTimes[i - 1] to dynamicRandomTimes[i].
            for (int i = 1; i < dynamicRandomTimes.Count; i++)
            {
                double dt = dynamicRandomTimes[i] - dynamicRandomTimes[i - 1];
                
                // There is a small but nonzero probability that multiple jumps can occur at the same time. In that case, dt is zero, and we will be keep adding jumps without diffusing.
                if (dt > 0.0)
                {
                    double q = (completedWienerProcess.Y[i] - completedWienerProcess.Y[i - 1]) / Math.Sqrt(dt); // q is a standard normal r.v.
                    EvolveCIRDiffusion(out processValue, out underlyingValue, lastUnderlyingValue, q, dt);
                }

                // If we happen to land on the nodes of requested time, then we record the process value.
                // Otherwise, it must be a jump event. We then proceed adding jumps.
                if (i == nextRequestedTimeIndex)
                {
                    jumpDiffusionProcess.Y[requestedTimeCount][scenarioIndex] = processValue;

                    if (nextRequestedTimeIndex < dynamicRandomTimes.Count - 1)
                        nextRequestedTimeIndex                   = dynamicIndexFromRequestedIndex[requestedTimeCount + 1];

                    lastUnderlyingValue                      = underlyingValue;
                    requestedTimeCount++;
                }
                else
                {
                    processValue       += CalcUtils.ExponentialInv(fJumpSizeIntensity, jumpSizeRandomSource.Values[jumpCount++]); // Jump sizes are exponentially distributed.
                    lastUnderlyingValue = Discretization_Scheme == CIRDiscretizationScheme.Zhu ? Math.Sqrt(processValue) : processValue;
                }
            }
        }

        /// <summary>
        /// Evolve the CIR diffusion (i.e., no jumps) between given time nodes.
        /// </summary>
        /// <param name="processValue">The simulated process value at (t + dt).</param>
        /// <param name="underlyingValue">The simulated underlying process value(i.e., sqrt process in Zhu's method) at (t + dt).</param>
        /// <param name="lastUnderlyingValue">The previously simulated underlying process(i.e., sqrt process in Zhu's method) value at time t.</param>
        /// <param name="q">A given realized instance of a standard normal random variable.</param>
        /// <param name="t">The given last simulated time.</param>
        /// <param name="dt">The given time interval between last and next simulation time nodes.</param>
        private void EvolveCIRDiffusion(out double processValue, out double underlyingValue, double lastUnderlyingValue, double q, double dt)
        {
            if (Discretization_Scheme == CIRDiscretizationScheme.Full_Truncation)
                EvolveFullTruncation(out processValue, out underlyingValue, lastUnderlyingValue, q, dt);
            else if (Discretization_Scheme == CIRDiscretizationScheme.Zhu)
                EvolveZhu(out processValue, out underlyingValue, lastUnderlyingValue, q, dt);
            else
                throw new AnalyticsException("Given discretization scheme not yet implemented.");
        }

        /// <summary>
        /// Evolve the CIR process according to a full truncation scheme.
        /// </summary>
        /// <param name="processValue">The simulated process value at (t + dt).</param>
        /// <param name="underlyingValue">The simulated underlying process value(i.e., sqrt process in Zhu's method) at (t + dt).</param>
        /// <param name="lastUnderlyingValue">The previously simulated underlying process(i.e., sqrt process in Zhu's method) value at time t.</param>
        /// <param name="q">A given realized instance of a standard normal random variable.</param>
        /// <param name="dt">The given time interval between last and next simulation time nodes.</param>
        private void EvolveFullTruncation(out double processValue, out double underlyingValue, double lastUnderlyingValue, double q, double dt)
        {
            double exp         = Math.Exp(-fMeanReversionSpeed * dt);
            double kTimeScale1 = fMeanReversionSpeed > 0.0 ? (1.0 - exp) / fMeanReversionSpeed : dt;
            double kTimeScale2 = exp * kTimeScale1;

            double lastYPos = Math.Max(lastUnderlyingValue, 0.0);
            double lastYNeg = Math.Min(lastUnderlyingValue, 0.0);
            double vol      = Math.Sqrt(fSigmaSqr * kTimeScale2 * lastYPos + fThetaKSigma2Over2 * kTimeScale1 * kTimeScale1) * q;

            underlyingValue = fThetaK * kTimeScale1 + lastYPos * exp + lastYNeg + vol;
            processValue = Math.Max(underlyingValue, 0.0);
        }

        /// <summary>
        /// Evolve the CIR process according to an explicit Zhu's scheme.
        /// </summary>
        /// <remarks>
        /// Assuming the underlying CIR variance process x(t):
        /// dx(t) = k * [theta - x(t)] dt * sigma * sqrt(x(t)) * dW(t)
        /// and the volatility process u(t) is defined as u(t) = sqrt(x(t)).
        /// This u(t) can be approximated as:
        /// du(t) = 0.5 * [volatilityTheta(dt, u(t)) - k * u(t)] * dt + 0.5 * sigma * dW(t).
        /// Details see Zhu et. al. [2008] A Simple and Exact Simulation Approach to Heston Model.
        /// Note that this method evolves the volatility process "u" only.
        /// </remarks>
        private void EvolveZhu(out double processValue, out double underlyingValue, double lastUnderlyingValue, double q, double dt)
        {
                double exp             = Math.Exp(-fMeanReversionSpeed * dt);
                double expHalf         = Math.Exp(-0.5 * fMeanReversionSpeed * dt);
                double kTimeScale1     = fMeanReversionSpeed > 0.0 ? (1.0 - exp) / fMeanReversionSpeed : dt;

                double vol             = Math.Sqrt(fSigma2Over4 * kTimeScale1) * q;
                double volatilityTheta = Math.Max(fThetaMinusSigma2Over4K * (1.0 - exp) + lastUnderlyingValue * lastUnderlyingValue * exp, 0.0);
                volatilityTheta        = fMeanReversionSpeed > 0.0 ? (Math.Sqrt(volatilityTheta) - lastUnderlyingValue * expHalf) / (1.0 - expHalf) : 0.0;

                underlyingValue        = volatilityTheta * (1.0 - expHalf) + lastUnderlyingValue * expHalf + vol;
                processValue           = underlyingValue * underlyingValue;
        }

        #endregion

        #region Random Seeds                                

        /// <summary>
        /// Prepare all required random sources for jump arrivals, jump sizes, and Brownian bridges.
        /// </summary>
        /// <param name="arrivalRandomSource">Random source for jump arrivals; a [0, 1] uniform distribution.</param>
        /// <param name="jumpSizeRandomSource">Random source for jump sizes; a [0, 1] uniform distribution.</param>
        /// <param name="brownianBridgeRandomSource">Random source for Brownian bridges; a standard normal distribution.</param>
        /// <param name="jumpArrivalSeeds">A vector of seeds for jump arrival simulation.</param>
        /// <param name="jumpSizeSeeds">A vector of seeds for jump size simulation.</param>
        /// <param name="brownianBridgeSeeds">A vector of seeds for Brownian bridge simulation.</param>
        /// <param name="jumpTotals">A vector of jump totals for all simulation scenarios.</param>
        /// <param name="scenarioIndex">The given current simulation scenario index.</param>
        /// <remarks>
        /// Given a simulation scenario (by the given simulation scenario index), if the total number of jumps is N,
        /// then each of the 3 random sources will simulate N instances of the random variables, since 
        /// we need to simulate N jump arrivals, N jump sizes, and bridge the given Brownian motion N times.
        /// Be careful that "jumpArrivalSeeds", "jumpSizeSeeds", "brownianBridgeSeeds", and "jumpTotals"
        /// are also vectors, but they are of the size of number of simulation scenarios.
        /// </remarks>
        private void GetRandomSources(out RandomVector arrivalRandomSource, out RandomVector jumpSizeRandomSource, out RandomVector brownianBridgeRandomSource, Vector jumpArrivalSeeds, Vector jumpSizeSeeds, Vector brownianBridgeSeeds, Vector jumpTotals, int scenarioIndex)
        {
            int jumpTotalInScenario    = (int)jumpTotals[scenarioIndex];
            int arrivalSeed            = (int)(jumpArrivalSeeds[scenarioIndex] * CalcUtils.LARGE);
            int jumpSizeSeed           = (int)(jumpSizeSeeds[scenarioIndex] * CalcUtils.LARGE);
            int brownianBridgeSeed     = (int)(brownianBridgeSeeds[scenarioIndex] * CalcUtils.LARGE);

            jumpSizeRandomSource       = new RandomVector(jumpTotalInScenario, RandomType.Uniform, jumpSizeSeed, VectorAllocation.AllocateDefault());
            arrivalRandomSource        = new RandomVector(jumpTotalInScenario, RandomType.Uniform, arrivalSeed, VectorAllocation.AllocateDefault());
            brownianBridgeRandomSource = new RandomVector(jumpTotalInScenario, RandomType.Normal, brownianBridgeSeed, VectorAllocation.AllocateDefault());

            jumpSizeRandomSource.Next(0);
            arrivalRandomSource.Next(0);
            brownianBridgeRandomSource.Next(0);
        }

        #endregion
    }

    /// <summary>
    /// Jump CIR hazard rate model, with static time grid.
    /// </summary>
    [Serializable]
    public abstract class JumpCIRHazardRateModelBase : SurvivalProbModel
    {
        public const string                    CorrelatedNormalFactorJCIRID = "HazardRateJumpCIR";

        public const string                    CorrelatedNomalJumpSizeID    = "HazardRateJumpSize";

        [NonSerialized]
        protected HazardRateJumpCIRProcess     fJumpCIRProcess              = null;

        [NonSerialized]
        protected CorrelatedNormal             fCorrelatedNormalCIR         = null;  // Correlated normal for building the CIR diffusion process.

        [NonSerialized]
        protected CorrelatedNormal             fCorrelatedNormalJump        = null;  // Correlated normal for building the hazard rate jump sizes.

        [NonSerialized]
        protected HazardRateJumpPoissonProcess fJumpPoissonProcess          = null;

        #region Model Constants
        // Cached value incorporating the market price of risk
        // These need to be serialized as they are only calculated when Theta or Kappa or Sigma or Lambda is set
        protected double                       fLongRunLevel                = 0.0;
        protected double                       fMeanReversionSpeed          = 0.0;

        // Commonly used model constants
        protected double                       fSigmaSqr                    = 0.0;   // = Sigma^2
        protected double                       fSigma2Over4                 = 0.0;   // = Sigma^2 / 4
        protected double                       fThetaMinusSigma2Over4K      = 0.0;   // = LongRunLevel - Sigma^2 / (4 * K)
        protected double                       fThetaK                      = 0.0;   // = LongRunLevel * MeanReversionSpeed
        protected double                       fThetaKSigma2Over2           = 0.0;   // = LongRunLevel * MeanReversionSpeed * Sigma^2 / 2
        protected double                       fH                           = 0.0;   // = Sqrt(MeanReversionSpeed^2 + 2*Sigma^2)
        protected double                       fPsi                         = 0.0;   // = MeanReversionSpeed + Sqrt(MeanReversionSpeed^2 + 2*Sigma^2)
        protected double                       fPsiZeta                     = 0.0;   // = MeanReversionSpeed + Sqrt(MeanReversionSpeed^2 + 2*Sigma^2) + 1 / Mean_Jump_Size
        protected double                       fAlphaExponent               = 0.0;   // = (2 * MeanReversionSpeed * LongRunLevel) / (Sigma^2)
        protected double                       fZetaExponent                = 0.0;   // =  2 * Jump_Arrival_Rate * (1 / Mean_Jump_Size) / (Sigma^2 - 2 * MeanReversionSpeed / Mean_Jump_Size - 2 / Mean_Jump_Size^2)
        protected double                       fZetaExponentPureJump        = 0.0;   // = -Jump_Arrival_Rate * Mean_Jump_Size
        protected double                       fJumpSizeIntensity           = 0.0;   // = 1 / Mean_Jump_Size

        #endregion 

        #region Properties Support

        protected YesNo                        fUseDyanmicJumpArrivals      = YesNo.No;
        private   double                       fTheta                       = 0.0;
        private   double                       fKappa                       = 0.0;
        private   double                       fSigma                       = 0.0;
        private   double                       fLambda                      = 0.0;
        private   double                       fInitialProcessValue         = 0.0;
        private   double                       fJumpArrivalRate             = 0.0;
        private   double                       fMeanJumpSize                = 0.0;
        private   CIRDiscretizationScheme      fDiscretizationScheme        = CIRDiscretizationScheme.Zhu;

        #endregion

        /// <summary>
        /// Initializes a new instance of the <see cref="JumpCIRHazardRateModel"/> class.
        /// </summary>
        protected JumpCIRHazardRateModelBase()
        {
            Use_Deterministic_Shift = YesNo.Yes;
        }

        /// <summary>
        /// The CIR model mean reversion level parameter theta.
        /// </summary>
        public double                  Reversion_Level           
        {
            get 
            { 
                return fTheta; 
            }

            set 
            { 
                fTheta = value; 
            }
        }

        /// <summary>
        /// The CIR model mean reversion speed parameter kappa.
        /// </summary>
        public double                  Reversion_Speed           
        {
            get 
            { 
                return fKappa; 
            }

            set 
            { 
                fKappa = value; 
            }
        }

        /// <summary>
        /// The CIR model volatility parameter sigma.
        /// </summary>
        public double                  Vol                       
        {
            get 
            { 
                return fSigma; 
            }

            set 
            {
                // While mathematically negative sigma is allowed, the possitibility of corrupted data is much more likely.
                // This restriction also makes certain expressions easier to implement.
                if (value >= 0.0)
                {
                    fSigma = value;
                }
                else
                {
                    throw new AnalyticsException(string.Format("The volatility parameter Sigma {0} cannot be negative.", value));
                }
            }
        }

        /// <summary>
        /// The CIR model market price of risk parameter lambda.
        /// </summary>
        public double                  Risk_Premium              
        {
            get 
            { 
                return fLambda; 
            }

            set 
            { 
                fLambda = value; 
            }
        }

        /// <summary>
        /// Jump arrival rate for the compound Poisson process.
        /// </summary>
        public double                  Jump_Arrival_Rate         
        {
            get
            {
                return fJumpArrivalRate;
            }

            set
            {
                if (value >= 0.0)
                {
                    fJumpArrivalRate = value;
                }
                else
                {
                    throw new AnalyticsException(string.Format("The jump arrival rate {0} cannot be negative.", value));
                }
            }
        }

        /// <summary>
        /// Mean of jump sizes for the compound Poisson process.
        /// </summary>
        public double                  Mean_Jump_Size            
        {
            get
            {
                return fMeanJumpSize;
            }

            set
            {
                if (value >= 0.0)
                {
                    fMeanJumpSize = value;
                }
                else
                {
                    throw new AnalyticsException(string.Format("The jump size mean {0} cannot be negative.", value));
                }
            }
        }

        /// <summary>
        /// The CIR model initial condition value.
        /// </summary>
        /// <remarks>
        /// If this value is zero, then the current short rate will be computed/used as the initial value.
        /// </remarks>
        public double                  Initial_Process_Value     
        {
            get
            {
                return fInitialProcessValue;
            }

            set
            {
                if (value >= 0.0)
                {
                    fInitialProcessValue = value;
                }
                else
                {
                    throw new AnalyticsException(string.Format("The initial process value {0} cannot be negative.", value));
                }
            }
        }

        /// <summary>
        /// Yes for making a deterministic shift so the term structure is consistent with current market price; No otherwise.
        /// </summary>
        public YesNo                   Use_Deterministic_Shift   
        {
            get; set; // Since this flag doesn't affect the underlying risk factor path, we don't have to reset cache for this change.
        }

        /// <summary>
        /// Selects the discretization scheme of the CIR process.
        /// </summary>
        public CIRDiscretizationScheme Discretization_Scheme     
        {
            get
            {
                return fDiscretizationScheme;
            }

            set
            {
                fDiscretizationScheme = value;
            }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (JumpCIRHazardRateModelBase)to;

            // Properties
            obj.Reversion_Level = this.Reversion_Level;
            obj.Reversion_Speed = this.Reversion_Speed;
            obj.Vol = this.Vol;
            obj.Risk_Premium = this.Risk_Premium;
            obj.Jump_Arrival_Rate = this.Jump_Arrival_Rate;
            obj.Mean_Jump_Size = this.Mean_Jump_Size;
            obj.Initial_Process_Value = this.Initial_Process_Value;
            obj.Use_Deterministic_Shift = this.Use_Deterministic_Shift;
            obj.Discretization_Scheme = this.Discretization_Scheme;

            // Fields
            obj.fLongRunLevel = this.fLongRunLevel;
            obj.fMeanReversionSpeed = this.fMeanReversionSpeed;
            obj.fSigmaSqr = this.fSigmaSqr;
            obj.fSigma2Over4 = this.fSigma2Over4;
            obj.fThetaMinusSigma2Over4K = this.fThetaMinusSigma2Over4K;
            obj.fThetaK = this.fThetaK;
            obj.fThetaKSigma2Over2 = this.fThetaKSigma2Over2;
            obj.fH = this.fH;
            obj.fPsi = this.fPsi;
            obj.fPsiZeta = this.fPsiZeta;
            obj.fAlphaExponent = this.fAlphaExponent;
            obj.fZetaExponent = this.fZetaExponent;
            obj.fZetaExponentPureJump = this.fZetaExponentPureJump;
            obj.fJumpSizeIntensity = this.fJumpSizeIntensity;
            obj.fUseDyanmicJumpArrivals = this.fUseDyanmicJumpArrivals;
        }

        /// <summary>
        /// Whether this model works correctly with stratified (non-path dependent) scenarios.
        /// </summary>
        public override bool SupportsStratifiedScenarios()
        {
            return false;
        }

        /// <summary>
        /// Validate the model arguments.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);
            ComputeMeanLevelAndReversionSpeed();

            if (fMeanReversionSpeed <= CalcUtils.MinReversionRate)
                errors.Add(ErrorLevel.Error, "Invalid parameters for " + GetType().Name + "." + fID.ToCode() + ", Reversion_Speed + Vol * Risk_Premium must be greater than " + CalcUtils.MinReversionRate);

            if (Reversion_Level <= 0.0)
                errors.Add(ErrorLevel.Error, "Invalid parameters for " + GetType().Name + "." + fID.ToCode() + ", Reversion_Level must be positive");

            if (fMeanReversionSpeed > CalcUtils.MinReversionRate && Reversion_Level > 0.0 && 2.0 * Reversion_Speed * Reversion_Level <= Vol * Vol)
                errors.Add(ErrorLevel.Warning, "Model parameters for " + GetType().Name + "." + fID.ToCode() + " do not satisfy Feller condition: 2 * Reversion_Speed * Reversion_Level > Vol * Vol");

            if (Use_Deterministic_Shift == YesNo.Yes && Initial_Process_Value <= 0.0)
                errors.Add(ErrorLevel.Error, "Invalid parameters for " + GetType().Name + "." + fID.ToCode() + ", Initial_Process_Value must be positive when Use_Deterministic_Shift is Yes");
            else if (Use_Deterministic_Shift == YesNo.No && Initial_Process_Value < 0.0)
                errors.Add(ErrorLevel.Error, "Invalid parameters for " + GetType().Name + "." + fID.ToCode() + ", Initial_Process_Value must be positive or zero");
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            string id = CorrelatedNormalFactorJCIRID + FactorID.CodeSeparator + fID;
            fJumpCIRProcess = riskFactors.RegisterFactor<HazardRateJumpCIRProcess>(id);

            // If factor models need to push values into risk factors it is traditionally done in AttachProcesses.
            // In this case the value may be derived from price factor state, so it should be transferred as a Vector so that AD can track it.
            // The required vector size is not known at this point, so provide a callback instead of a value. By the time the callback is used the
            // vector size (the number of scenarios) will have been set.
            fJumpCIRProcess.SetInitialValueCallback(GetProcessInitialValue);

            fCorrelatedNormalCIR = riskFactors.RegisterCorrelatedNormal(id);

            if (JumpParametersAreSignificant())
            {
                fJumpPoissonProcess = riskFactors.RegisterIdiosyncratic<HazardRateJumpPoissonProcess>(fID);
                fJumpPoissonProcess.Lambda = Jump_Arrival_Rate;

                if (fUseDyanmicJumpArrivals == YesNo.No)
                {
                    // In static jump arrival case, we in general can have multiple jumps occuring at the end of a period.
                    // Since individual jump sizes are exponentially distributed, jump sizes at the end of a period is in general Erlang distributed.
                    // This additional source of random numbers is used to realize the Erlang distribution.
                    string jumpID         = CorrelatedNomalJumpSizeID + FactorID.CodeSeparator + fID;
                    fCorrelatedNormalJump = riskFactors.RegisterCorrelatedNormal(jumpID);
                }
            }
        }

        /// <inheritdoc />
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            base.GeneratePaths(generator);
            CalculateCommonModelConstants();

            if (fJumpCIRProcess.AlreadyHasPath())
                return;

            bool             simulateJumps   = JumpParametersAreSignificant() && generator.IsPathDependant;
            PriceFactorList  priceFactors    = generator.PriceFactors;

            TimeGridIterator scenarioGrid    = generator.TimeIterator();
            VectorCurve      normalValuesCIR = fCorrelatedNormalCIR.Normals;
            VectorCurve      processJCIR     = generator.InitialiseRiskFactorPath(fJumpCIRProcess);

            using (var cache = Vector.Cache(priceFactors.NumScenarios))
            {
                // Step(1): Preparing initial conditions.
                Vector processValue          = cache.Get();
                Vector underlyingValue       = cache.Get();
                Vector lastUnderlyingValue   = cache.Get(Discretization_Scheme == CIRDiscretizationScheme.Zhu ? VectorMath.Sqrt(fJumpCIRProcess.Path()[0]) : fJumpCIRProcess.Path()[0]);
                Vector jumpSize              = simulateJumps ? cache.Get() : null;
                Vector jumpsInPeriod         = simulateJumps ? cache.Get() : null;
                Vector uniformRandomVariable = simulateJumps ? cache.Get() : null;

                int index = 0;       // index keeps track of time grid index.
                scenarioGrid.Next(); // The first scenario grid value is assumed to be zero; zero vector already appended there, so we skip it.
                while (scenarioGrid.Next())
                {
                    // Note that this model cannot support stratified sampling in earnest.
                    // However, in case stratification is indeed requested, one-step simulation from time zero to each horizon
                    // is performed, and in such case the stochasticity of the volatility process is lost.
                    // However, for extremely short term simulations (e.g., 1d, 2d market simulation), perhaps
                    // this approach still has some marginal value.
                    if (!generator.IsPathDependant)
                    {
                        index = 0;
                        lastUnderlyingValue.Assign(Discretization_Scheme == CIRDiscretizationScheme.Zhu ? VectorMath.Sqrt(fJumpCIRProcess.Path()[0]) : fJumpCIRProcess.Path()[0]);  // Resets everything to time zero values.
                    }
                    else
                    {
                        index++; // index == 0 is for initial condition and t == 0. So index starts with 1.
                    }

                    double dt = generator.IsPathDependant ? scenarioGrid.Delta : scenarioGrid.T;
                    Vector q  = cache.Get(normalValuesCIR.Y[index]);

                    // Step(2): Simulate diffusion process.
                    EvolveCIRDiffusion(processValue, underlyingValue, lastUnderlyingValue, q, dt);

                    // Step(3): Simulate jump process.
                    if (simulateJumps)
                    {
                        jumpsInPeriod.Assign(fJumpPoissonProcess.Path().Y[index] - fJumpPoissonProcess.Path().Y[index - 1]);
                        uniformRandomVariable.AssignElements(n => CalcUtils.N(fCorrelatedNormalJump.Normals.Y[index][n]));
                        jumpSize.AssignElements(n => jumpsInPeriod[n] > 0.0 ? CalcUtils.ErlangInv((int)jumpsInPeriod[n], fJumpSizeIntensity, uniformRandomVariable[n]) : 0.0);
                        processValue.Add(jumpSize);
                    }

                    // Step(4): Record results and repeat.
                    processJCIR.AppendVector(scenarioGrid.T, processValue);

                    if (simulateJumps)
                    {
                        if (Discretization_Scheme == CIRDiscretizationScheme.Zhu)
                            underlyingValue.AssignConditional(jumpSize > 0.0, VectorMath.Sqrt(processValue), underlyingValue);
                        else
                            underlyingValue.Assign(processValue);
                    }

                    lastUnderlyingValue.DestructiveAssign(underlyingValue);
                }
            }
        }

        /// <summary>
        /// Update the common constants with appropriate value.
        /// </summary>
        protected void CalculateCommonModelConstants()
        {
            ComputeMeanLevelAndReversionSpeed();
            fSigmaSqr               = Vol * Vol;
            fSigma2Over4            = 0.25 * fSigmaSqr;
            fThetaMinusSigma2Over4K = fMeanReversionSpeed > 0.0 ? fLongRunLevel - 0.25 * Vol * Vol / fMeanReversionSpeed : fLongRunLevel;
            fThetaK                 = fLongRunLevel * fMeanReversionSpeed;
            fThetaKSigma2Over2      = 0.5 * fThetaK * fSigmaSqr;
            fH                      = Math.Sqrt(fMeanReversionSpeed * fMeanReversionSpeed + 2.0 * fSigmaSqr);
            fPsi                    = fMeanReversionSpeed + fH;
            fAlphaExponent          = Vol > CalcUtils.TINY ? 2.0 * fMeanReversionSpeed * fLongRunLevel / fSigmaSqr : 0.0;
            fPsiZeta                = fPsi + 2.0 * Mean_Jump_Size;
            fZetaExponent           = Math.Abs(Mean_Jump_Size - 0.5 * (fH - fMeanReversionSpeed)) > CalcUtils.TINY ?
                                      2.0 * Jump_Arrival_Rate * Mean_Jump_Size / (fSigmaSqr - 2.0 * fMeanReversionSpeed * Mean_Jump_Size - 2.0 * Mean_Jump_Size * Mean_Jump_Size) : 0.0;
            fZetaExponentPureJump   = Mean_Jump_Size > CalcUtils.TINY ? -Jump_Arrival_Rate / Mean_Jump_Size : 0.0;
            fJumpSizeIntensity      = 1.0 / Mean_Jump_Size;
        }

        #region Properties Support                          

        /// <summary>
        /// Compute the mean reversion speed and long run mean taking into account the market price of risk.
        /// </summary>
        protected void ComputeMeanLevelAndReversionSpeed()
        {
            fMeanReversionSpeed = Reversion_Speed + Vol * Risk_Premium;
            fLongRunLevel = (fMeanReversionSpeed > 0.0 ? Reversion_Speed * Reversion_Level / fMeanReversionSpeed : Reversion_Level);
        }

        /// <summary>
        /// Returns the JCIR process initial value.
        /// </summary>
        protected void GetProcessInitialValue(Vector initialValue)
        {
            // If Initial_Process_Value is specified then use it.
            // Validation ensures Initial_Process_Value > 0 when Use_Deterministic_Shift is Yes (JCIR++).
            if (Initial_Process_Value > 0.0)
            {
                initialValue.Assign(Initial_Process_Value);
            }
            else
            {
                // Calculate estimate of h(0)
                ComputeInitialShortHazardRate(initialValue);

                // If estimate not positive then use Reversion_Level (validation ensures Reversion_Level > 0)
                initialValue.AssignConditional(initialValue > 0.0, initialValue, Reversion_Level);
            }
        }

        /// <summary>
        /// True if jump arrivals and jump sizes are large enough to warrant jump simulation.
        /// </summary>
        protected bool JumpParametersAreSignificant()
        {
            return Jump_Arrival_Rate >= CalcUtils.TINY && Mean_Jump_Size >= CalcUtils.TINY;
        }

        #endregion

        #region Model Implied Survival Probability Formulae 

        /// <summary>
        /// The survival probability at time t at horizon u given the risk factor process value at time t.
        /// </summary>
        /// <param name="vout">The survival probability.</param>
        /// <param name="t">The given simulation time t.</param>
        /// <param name="u">The given horizon time u.</param>
        /// <param name="processValue">The risk factor process value at time t.</param>
        /// <remarks>
        /// This is akin to the interest rate discount factor, and is given by
        /// survivalProb(t, u) = Exp(-int_t^u h(v)*dv), where h(t) is the (instantaneous short term) hazard rate.
        /// </remarks>
        protected void SurvivalProbability(Vector vout, double t, double u, Vector processValue)
        {
            ModelImpliedSurvivalProbability(vout, t, u, processValue);

            // Making JCIR++ disterministic shift adjustment
            if (Use_Deterministic_Shift == YesNo.Yes)
            {
                using (var cache = Vector.CacheLike(vout))
                {
                    Vector initialValue = cache.Get();
                    GetProcessInitialValue(initialValue);
                    Vector spu = cache.Get();
                    ModelImpliedSurvivalProbability(spu, 0, u, initialValue);
                    Vector spt = cache.Get();
                    ModelImpliedSurvivalProbability(spt, 0, t, initialValue);
                    Vector modelInitialForwardDF = cache.Get(spu / spt);
                    vout.MultiplyBy(MarketInitialSurvivalProbability(u) / MarketInitialSurvivalProbability(t) / modelInitialForwardDF);
                }
            }
        }

        /// <summary>
        /// The survival probability implied by the base JCIR model, at time t at horizon u given the risk factor process value at time t.
        /// </summary>
        /// <param name="vout">The model implied survival probability.</param>
        /// <param name="t">The given simulation time t.</param>
        /// <param name="u">The given horizon time u.</param>
        /// <param name="processValue">The risk factor process value at time t.</param>
        /// <remarks>
        /// This is the closed form survival probablity (or discount factor) implied by the base JCIR model.
        /// However, this closed form solution is in general not in agreement with the time-zero term
        /// structure of hazard rates. To achieve such an agreement,one needs to apply a deterministic shift to it.
        /// </remarks>
        private void ModelImpliedSurvivalProbability(Vector vout, double t, double u, Vector processValue)
        {
            double a = GetModelCoefficientA(t, u);
            double b = GetModelCoefficientB(t, u);

            vout.Assign(a * VectorMath.Exp(-b * processValue));
        }

        /// <summary>
        /// The survival probability implied by the base JCIR model, at time t at horizon u given the risk factor process value at time t.
        /// </summary>
        /// <param name="t">The given simulation time t.</param>
        /// <param name="u">The given horizon time u.</param>
        /// <param name="processValue">The risk factor process value at time t.</param>
        /// <returns>The model implied survival probability.</returns>
        private double ModelImpliedSurvivalProbability(double t, double u, double processValue)
        {
            double a = GetModelCoefficientA(t, u);
            double b = GetModelCoefficientB(t, u);

            return a * Math.Exp(-b * processValue);
        }

        /// <summary>
        /// Calculates the model coefficient A(t, u).
        /// </summary>
        /// <remarks>
        /// By definition A(t, u) = alpha(t, u) * zeta(t, u).
        /// </remarks>
        private double GetModelCoefficientA(double t, double u)
        {
                return GetModelCoefficientAlpha(t, u) * GetModelCoefficientZeta(t, u);
        }

        /// <summary>
        /// Calculates the model coefficient A(t, u).
        /// </summary>
        /// <remarks>
        /// By definition, alpha(t, u) = {{2*h*Exp[(k+h)*(u-t)/2]} / {2*h + (k+h)*[exp((u-t)*h) - 1]}}^(k*theta/sigma^2),
        /// where h = sqrt(k^2 + 2 * sigma^2), and k = mean reversion speed.
        /// </remarks>
        private double GetModelCoefficientAlpha(double t, double u)
        {
            if (Vol >= CalcUtils.TINY && fMeanReversionSpeed > 0.0)
            {
                double dt              = u - t;
                double expMinusOne     = Math.Exp(dt * fH) - 1.0;
                double logDenominator  = fAlphaExponent * Math.Log(2.0 * fH + fPsi * expMinusOne);
                double logNumerator    = fAlphaExponent * (Math.Log(2.0 * fH) + 0.5 * fPsi * dt);

                // Note typically logNumerator is very close to logDenominator, and one has to careful
                // to avoid catastrophic cancellation.
                return Math.Exp(logNumerator - logDenominator);
            }
            else if (fMeanReversionSpeed > 0.0)
            {
                return Math.Exp(fLongRunLevel * (GetModelCoefficientB(t, u) - (u - t)));
            }
            else
            {
                return 1.0;
            }
        }

        /// <summary>
        /// Calculates the model coefficient zeta(t, u).
        /// </summary>
        /// <remarks>
        /// By definition, zeta(t, u) = {{2*h*Exp[(k+h+2*gamma)*(u-t)/2]} / {2*h + (k+h+2*gamma)*[exp((u-t)*h) - 1]}}^(exponent),
        /// where h = sqrt(k^2 + 2 * sigma^2), gamma = 1 / Mean_Jump_Size, and
        /// exponent = 2*alpha*gamma / (sigma^2 - 2 * k * gamma - 2 * gamma^2), where
        /// k = mean reversion speed.
        /// In the special limit where (exponent) is zero, then zeta is simply 1.
        /// </remarks>
        private double GetModelCoefficientZeta(double t, double u)
        {
            if (JumpParametersAreSignificant())
                return 1.0;

            if (Vol >= CalcUtils.TINY || fMeanReversionSpeed > 0.0)
            {
                double dt              = u - t;
                double expMinusOne     = Math.Exp(dt * fH) - 1.0;
                double logDenominator  = fZetaExponent * Math.Log(2.0 * fH + fPsiZeta * expMinusOne);
                double logNumerator    = fZetaExponent * (Math.Log(2.0 * fH) + 0.5 * fPsiZeta * dt);

                // Note typically logNumerator is very close to logDenominator, and one has to careful
                // to avoid catastrophic cancellation.
                return Math.Exp(logNumerator - logDenominator);
            }
            else
            {
                double argument = Math.Exp(Mean_Jump_Size * (u - t)) / (1.0 + Mean_Jump_Size * (u - t));
                return Math.Pow(argument, fZetaExponentPureJump);
            }
        }

        /// <summary>
        /// Calculates the model coefficient B(t, u).
        /// </summary>
        /// <remarks>
        /// By definition, B(t, u) = {2*[exp((u-t)*h) - 1]} / {2*h + (k+h)*[exp((u-t)*h) - 1]},
        /// where h = sqrt(k^2 + 2 * sigma^2), and k = mean reversion speed.
        /// </remarks>
        private double GetModelCoefficientB(double t, double u)
        {
            if (Vol >= CalcUtils.TINY || fMeanReversionSpeed > 0.0)
            {
                double dt = u - t;
                double expMinusOne = Math.Exp(dt * fH) - 1.0;
                double overDenominator = 1.0 / (2.0 * fH + fPsi * expMinusOne);

                return 2.0 * expMinusOne * overDenominator;
            }
            else
            {
                return (u - t);
            }
        }

        #endregion

        #region Process Evolution Discretization            

        /// <summary>
        /// Evolve the CIR diffusion (i.e., no jumps) between given time nodes.
        /// </summary>
        /// <param name="processValue">The simulated process value at (t + dt).</param>
        /// <param name="underlyingValue">The simulated underlying process value(i.e., sqrt process in Zhu's method) at (t + dt).</param>
        /// <param name="lastUnderlyingValue">The previously simulated underlying process(i.e., sqrt process in Zhu's method) value at time t.</param>
        /// <param name="q">A given realized instance of a standard normal random variable.</param>
        /// <param name="t">The given last simulated time.</param>
        /// <param name="dt">The given time interval between last and next simulation time nodes.</param>
        private void EvolveCIRDiffusion(Vector processValue, Vector underlyingValue, Vector lastUnderlyingValue, Vector q, double dt)
        {
            if (Discretization_Scheme == CIRDiscretizationScheme.Full_Truncation)
                EvolveFullTruncation(processValue, underlyingValue, lastUnderlyingValue, q, dt);
            else if (Discretization_Scheme == CIRDiscretizationScheme.Zhu)
                EvolveZhu(processValue, underlyingValue, lastUnderlyingValue, q, dt);
            else
                throw new AnalyticsException("Given discretization scheme not yet implemented.");
        }

        /// <summary>
        /// Evolve the CIR process according to a full truncation scheme.
        /// </summary>
        /// <param name="processValue">The simulated process value at (t + dt).</param>
        /// <param name="underlyingValue">The simulated underlying process value(i.e., sqrt process in Zhu's method) at (t + dt).</param>
        /// <param name="lastUnderlyingValue">The previously simulated underlying process(i.e., sqrt process in Zhu's method) value at time t.</param>
        /// <param name="q">A given realized instance of a standard normal random variable.</param>
        /// <param name="dt">The given time interval between last and next simulation time nodes.</param>
        private void EvolveFullTruncation(Vector processValue, Vector underlyingValue, Vector lastUnderlyingValue, Vector q, double dt)
        {
            using (var cache = Vector.CacheLike(lastUnderlyingValue))
            {
                double exp         = Math.Exp(-fMeanReversionSpeed * dt);
                double kTimeScale1 = fMeanReversionSpeed > 0.0 ? (1.0 - exp) / fMeanReversionSpeed : dt;
                double kTimeScale2 = exp * kTimeScale1;

                Vector lastYPos = cache.Get(VectorMath.Max(lastUnderlyingValue, 0.0));
                Vector lastYNeg = cache.Get(VectorMath.Min(lastUnderlyingValue, 0.0));
                Vector vol      = cache.Get(VectorMath.Sqrt(fSigmaSqr * kTimeScale2 * lastYPos + fThetaKSigma2Over2 * kTimeScale1 * kTimeScale1) * q);

                underlyingValue.Assign(fThetaK * kTimeScale1 + lastYPos * exp + lastYNeg + vol);
                processValue.AssignMax(underlyingValue, 0.0);
            }
        }

        /// <summary>
        /// Evolve the CIR process according to an explicit Zhu's scheme.
        /// </summary>
        /// <remarks>
        /// Assuming the underlying CIR variance process x(t):
        /// dx(t) = k * [theta - x(t)] dt * sigma * sqrt(x(t)) * dW(t)
        /// and the volatility process u(t) is defined as u(t) = sqrt(x(t)).
        /// This u(t) can be approximated as:
        /// du(t) = 0.5 * [volatilityTheta(dt, u(t)) - k * u(t)] * dt + 0.5 * sigma * dW(t).
        /// Details see Zhu et. al. [2008] A Simple and Exact Simulation Approach to Heston Model.
        /// Note that this method evolves the volatility process "u" only.
        /// </remarks>
        private void EvolveZhu(Vector processValue, Vector underlyingValue, Vector lastUnderlyingValue, Vector q, double dt)
        {
            using (var cache = Vector.CacheLike(lastUnderlyingValue))
            {
                double exp             = Math.Exp(-fMeanReversionSpeed * dt);
                double expHalf         = Math.Exp(-0.5 * fMeanReversionSpeed * dt);
                double kTimeScale1     = fMeanReversionSpeed > 0.0 ? (1.0 - exp) / fMeanReversionSpeed : dt;

                Vector vol             = cache.Get(Math.Sqrt(fSigma2Over4 * kTimeScale1) * q);
                Vector volatilityTheta = cache.Get(VectorMath.Max(fThetaMinusSigma2Over4K * (1.0 - exp) + lastUnderlyingValue * lastUnderlyingValue * exp, 0.0));
                if (fMeanReversionSpeed > 0.0)
                    volatilityTheta.Assign((VectorMath.Sqrt(volatilityTheta) - lastUnderlyingValue * expHalf) / (1.0 - expHalf));
                else
                    volatilityTheta.Assign(0.0);

                underlyingValue.Assign(volatilityTheta * (1.0 - expHalf) + lastUnderlyingValue * expHalf + vol);
                processValue.AssignSqr(underlyingValue);
            }
        }

        #endregion

        #region Initial Market Conditions

        /// <summary>
        /// Calculate the market implied, time zero survival probability at horizon t.
        /// </summary>
        /// <param name="t">The given horizon t.</param>
        /// <returns>
        /// This is SurvivalProb(0, t) as implied by current market data's term structure of hazard rates,
        /// and is akin to the time zero market implied discount factor for interest rates.
        /// </returns>
        private VectorInter MarketInitialSurvivalProbability(double t)
        {
            return VectorMath.Exp(-fPriceFactor.GetVectorCurve()[t]);
        }

        /// <summary>
        /// Returns the short term hazard rate at time 0 from the time zero price factor curve.
        /// </summary>
        private void ComputeInitialShortHazardRate(Vector shortRate)
        {
            shortRate.Clear();

            var curve = fPriceFactor.GetVectorCurve();
            if (curve.X[0] > 0.0)
                shortRate.Assign(curve.Y[0] / curve.X[0]);
            else if (curve.Count >= 2)
                shortRate.Assign((curve.Y[1] - curve.Y[0]) / (curve.X[1] - curve.X[0]));
        }

        #endregion
    }
}