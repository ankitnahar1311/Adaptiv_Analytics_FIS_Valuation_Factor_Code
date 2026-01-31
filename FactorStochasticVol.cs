// <summary>
// Implementation of Stochastic Volatility models, 
// includes an abstract base class for a multi factor asset price model 
// and its asset price vol model and a concrete implementation
// of a single factor Heston model and a Two Factor With Jump model (MSVJY).
// </summary>
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Interface for Stochastic Volatility model for asset price.
    /// </summary>
    public interface IStochasticVolatilityModel
    {
        /// <summary>
        /// Calculate the undiscounted price of a European option at time t for a given strike and tExpiry in the asset modelling currency.
        /// </summary>
        /// <remarks>
        /// For a call option, sign = +1, for a put option, sign = -1.
        /// </remarks>
        void CalculateUndiscountedDomesticEuropeanOptionPrice(Vector priceOut, Vector forwardOut, double t, Vector spot, Vector strike, double tExpiry, Vector sign, bool inTheMoney);

        /// <summary>
        /// Calculate the Black Scholes implied volatility at time t for moneyness spot/strike and tExpiry given the stochastic volatility simulated spot values.
        /// </summary>
        void GetSimulatedVolatility(Vector volatility, double t, Vector spot, Vector strike, double tExpiry);
    }

    /// <summary>
    /// Dummy class that returns the names of the correlated normals.
    /// </summary>
    public static class HestonCorrelatedNormalNames
    {
        // Heston Asset process name.
        public static readonly string fAssetName = "HestonNormalProcessLnS" + FactorID.CodeSeparator;

        // Heston Volatility process name.
        public static readonly string fVolName = "HestonNormalProcessU" + FactorID.CodeSeparator;
    }

    /// <summary>
    /// Heston s(t) = ln(S(t)) process risk factor.
    /// </summary>
    /// <remarks>
    /// This factor is stressed and evolved explicitly by the factor model, so does not support
    /// Evolve, Stress, or DriverVol.
    /// </remarks>
    [Serializable, DisplayName("Heston Risk Factor Ln S")]
    public class HestonRiskFactorLnS : RiskFactor
    {
        /// <summary>
        /// Value of this factor's paths at t=0.
        /// </summary>
        public override void InitialValue(Vector vout)
        {
            vout.Assign(1.0);
        }
    }

    /// <summary>
    /// Heston U(t) (volatility) process risk factor.
    /// </summary>
    /// <remarks>
    /// This factor is stressed and evolved explicitly by the factor model, so does not support
    /// Evolve, Stress, or DriverVol.
    /// </remarks>
    [Serializable, DisplayName("Heston Risk Factor U")]
    public class HestonRiskFactorU : RiskFactor
    {
        private double fInitialValue = 0.0;

        /// <summary>
        /// Stores the value of the risk factor at time 0.
        /// </summary>
        public void SetInitialValue(double initialValue)
        {
            fInitialValue = initialValue;
        }

        /// <summary>
        /// Value of this factor's paths at t=0.
        /// </summary>
        public override void InitialValue(Vector vout)
        {
            vout.Assign(fInitialValue);
        }
    }

    /// <summary>
    /// Risk factor : Jump Poisson Process.
    /// </summary>
    [Serializable,
    DisplayName("Heston Jump Poisson Process")]
    public class HestonJumpPoissonProcess : PoissonProcess
    {
    }

    /// <summary>
    /// A class to store the current state of a stochastic volatility model.
    /// </summary>
    [Serializable]
    public class CurrentStateSv
    {
        protected int fNumberOfDriverProcesses = 0;

        /// <summary>
        /// Get Time to Expiry.
        /// </summary>
        public double TimeToExpiry { get; private set; }

        /// <summary>
        /// Get the Forward Price.
        /// </summary>
        public Vector ForwardPrice { get; private set; }

        /// <summary>
        /// Get the Strike.
        /// </summary>
        public Vector Strike { get; private set; }

        /// <summary>
        /// Get Variance.
        /// </summary>
        public Vector[] Variance { get; private set; }

        /// <summary>
        /// Initialize the fields that are for a vector of a given size.
        /// </summary>
        public void Initialise(int size)
        {
            TimeToExpiry = 0.0;
            ForwardPrice = Vector.Create(size);
            Strike       = Vector.Create(size);
            Variance     = new Vector[fNumberOfDriverProcesses];

            for (int i = 0; i < fNumberOfDriverProcesses; i++)
                Variance[i] = Vector.Create(size);
        }

        /// <summary>
        /// Store values all at once.
        /// </summary>
        public void Update(double timeToExpiry, Vector forwardPrice, Vector strike, Vector[] variance)
        {
            TimeToExpiry = timeToExpiry;
            ForwardPrice.Assign(forwardPrice);
            Strike.Assign(strike);

            for (int i = 0; i < Variance.Length; i++)
                Variance[i].Assign(variance[i]);
        }
    }

    /// <summary>
    /// A class to store the current state of a stochastic volatility model.
    /// </summary>
    [Serializable]
    public class CurrentStateHeston : CurrentStateSv
    {
        /// <summary>
        /// Initializes a new instance of the CurrentStateHeston class.
        /// </summary>
        public CurrentStateHeston()
        {
            fNumberOfDriverProcesses = 1;
        }

        /// <summary>
        /// Get or set the Index Integral, used to determine which pseudo-probability will be computed in the
        /// quasi-closed form solution for European option prices.
        /// </summary>
        public int IndexIntegral { get; set; }
    }

    /// <summary>
    /// A class to store the current state of a Two Factor With Jump model (MSVJY) volatility model.
    /// </summary>
    [Serializable]
    public class CurrentStateMsvjy : CurrentStateSv
    {
        /// <summary>
        /// Initializes a new instance of the CurrentStateMsvjy class.
        /// </summary>
        public CurrentStateMsvjy()
        {
            fNumberOfDriverProcesses = 2;
        }

        /// <summary>
        /// Value of the real part in the function used to compute European prices under MSVJY.
        /// </summary>
        /// <remarks> Must only be equal to 0 or 1.</remarks>
        public int RealA { get; set; }

        /// <summary>
        /// Sign of the imaginary part in the function used to compute European prices under MSVJY.
        /// </summary>
        /// <remarks> Must only be equal to -1 or 1.</remarks>
        public int ImaginaryB { get; set; }
    }

    /// <summary>
    /// Base Class for SV Asset Price Models.
    /// </summary>
    /// <typeparam name="TCurrentState">Type of the class holding the information on state variables.</typeparam>
    [Serializable]
    public abstract class SvAssetPriceModel<TCurrentState> : GBMDriftAndVolTSAssetPriceModel, IStochasticVolatilityModel
        where TCurrentState : CurrentStateSv, new()
    {
        // Current State of the model.
        [NonSerialized]
        protected TCurrentState fCurrentState = null;

        /// <summary>
        /// Calculate the undiscounted price of a European option at time t for a given strike and tExpiry in the asset modelling currency.
        /// </summary>
        /// <remarks>
        /// Both the option price and the forward are set within the function.
        /// For a call option, sign = +1, for a put option, sign = -1.
        /// </remarks>
        public abstract void CalculateUndiscountedDomesticEuropeanOptionPrice(Vector vout, Vector forward, double t, Vector spot, Vector strike, double tExpiry, Vector sign, bool inTheMoney);

        /// <summary>
        /// Calculate the Black Scholes implied volatility at time t for moneyness spot/strike and tExpiry given the stochastic volatility simulated spot values.
        /// </summary>
        public void GetSimulatedVolatility(Vector volatility, double t, Vector spot, Vector strike, double tExpiry)
        {
            if (fCurrentState == null)
            {
                return;
            }

            using (var cache = Vector.CacheLike(volatility))
            {
                Vector spotModel = spot == null ? cache.Get(1.0) : cache.Get(spot);
                Vector strikeModel = strike == null ? cache.Get(1.0) : cache.Get(strike);
                Vector sign = cache.Get();
                Vector forward = cache.Get();
                Vector optionPrice = cache.Get();

                CalculateUndiscountedDomesticEuropeanOptionPrice(optionPrice, forward, t, spotModel, strikeModel, tExpiry, sign, true);

                PricingFunctions.ComputeVolFromUndiscountedEuropeanOptionPrice(volatility, optionPrice, forward, strikeModel, tExpiry - t, sign);
            }
        }

        /// <summary>
        /// Whether this model works correctly with stratified (non-path dependent) scenarios.
        /// </summary>
        public override bool SupportsStratifiedScenarios()
        {
            return false;
        }

        /// <inheritdoc />
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            int numScenarios = generator.PriceFactors.NumScenarios;

            base.GeneratePaths(generator);

            if (numScenarios < 1)
                return;

            InitialiseCurrentState(numScenarios);
        }

        /// <summary>
        /// Initialise current state.
        /// </summary>
        public void InitialiseCurrentState(int numberOfScenarios)
        {
            fCurrentState = new TCurrentState();
            fCurrentState.Initialise(numberOfScenarios);
        }

        /// <summary>
        /// Set the strike and spot given a spot reference price simulated by the model so any moneyness can be retrieved from the model.
        /// </summary>
        protected static void SetOptionParameters(Vector spot, Vector strike, Vector spotReference)
        {
            // Compute the strike model that corresponds to the moneyness passed as argument
            strike.Assign(spotReference * strike / spot);
            spot.Assign(spotReference);
        }
    }

    /// <summary>
    /// Base Class for Heston Asset Price Models.
    /// </summary>
    /// <remarks> Support multi factor driver processes (same number of factors for the asset and the volatility dynamics).</remarks>
    /// <typeparam name="TCurrentState">Type of the class holding the information on state variables.</typeparam>
    [Serializable]
    public abstract class SingleAndMultiFactorHestonAssetPriceModelBase<TCurrentState> : SvAssetPriceModel<TCurrentState>
        where TCurrentState : CurrentStateSv, new()
    {
        // Correlated Normal Processes.
        [NonSerialized]
        protected CorrelatedNormal[] fCorrelatedNormalAsset;
        [NonSerialized]
        protected CorrelatedNormal[] fCorrelatedNormalVol;

        // State variables for the asset and variance (vol * vol) diffusions.
        [NonSerialized]
        protected HestonRiskFactorLnS fStateVariableAsset;
        [NonSerialized]
        protected HestonRiskFactorU[] fStateVariableVol;

        // Modified parameters for evolution either under the Risk neutral or Real world measure.
        [NonSerialized]
        protected double[] fKappaEvolution;
        [NonSerialized]
        protected double[] fThetaEvolution;
        [NonSerialized]
        protected double[] fVolOfVolU;

        protected int fNumProcesses = 1;

        /// <summary>
        /// Take control of generating paths for RiskFactors this PriceModel owns.  I.e. been created by calling RegisterFactor in the RegisterDependent method.
        /// </summary>
        /// <remarks>
        /// As path-dependent models without closed forms, Heston models cannot intrinsically support stratified sampling. 
        /// However, the models cope with stratification by performing a one-step simulation from time zero to the desired horizon.
        /// The stochastic volatility feature of the model is obviously lost in the stratified case.
        /// </remarks>
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            base.GeneratePaths(generator);

            fKappaEvolution = new double[fNumProcesses];
            fThetaEvolution = new double[fNumProcesses];
            fVolOfVolU      = new double[fNumProcesses];

            var scenarioGrid = generator.TimeIterator();
            var processVol   = new VectorCurve[fNumProcesses];
            var processAsset = generator.InitialiseRiskFactorPath(fStateVariableAsset);

            PrepareFieldsAndStateVariables();

            for (int i = 0; i < fNumProcesses; i++)
                processVol[i] = generator.InitialiseRiskFactorPath(fStateVariableVol[i]);

            RateCurve assetLambda = GetRiskNeutral() == YesNo.Yes ? Risk_Premium : null;

            using (var cache = Vector.Cache(generator.PriceFactors.NumScenarios))
            {
                int timeStepIndex = 1;
                double assetRiskPremium = assetLambda == null ? 0.0 : assetLambda[0];
                scenarioGrid.Next();

                // NOTE The state variable stores the variance contrary to the following vector which store the volatility.
                var previousVol            = new Vector[fNumProcesses];

                Vector currentAsset        = cache.GetClear();
                Vector currentVol          = cache.Get();
                Vector standardNormalAsset = cache.Get();
                Vector standardNormalVol   = cache.Get();
                Vector initialValue        = cache.Get();

                for (int driverProcessIndex = 0; driverProcessIndex < fNumProcesses; driverProcessIndex++)
                {
                    fStateVariableVol[driverProcessIndex].InitialValue(initialValue);
                    previousVol[driverProcessIndex] = cache.Get(VectorMath.Sqrt(initialValue));
                }

                while (scenarioGrid.Next())
                {
                    double dt = generator.IsPathDependant ? scenarioGrid.Delta : scenarioGrid.T;

                    // Nothing done in this base class. Overridden in child classes if needed.
                    AdjustAsset(currentAsset, timeStepIndex, !generator.IsPathDependant, dt);

                    // The normal variables (corresponding to the standardized increments of the Wiener processes) are assumed already correlated by the framework.
                    for (int driverProcessIndex = 0; driverProcessIndex < fNumProcesses; driverProcessIndex++)
                    {
                        // Asset Evolution.
                        standardNormalAsset.Assign(fCorrelatedNormalAsset[driverProcessIndex].Normals.Y[!generator.IsPathDependant ? 0 : timeStepIndex]);
                        GetNextStepAsset(currentAsset, standardNormalAsset, assetRiskPremium, previousVol[driverProcessIndex], dt);

                        if (generator.IsPathDependant)
                        {
                            // Volatility Evolution.
                            standardNormalVol.Assign(fCorrelatedNormalVol[driverProcessIndex].Normals.Y[timeStepIndex]);
                            GetNextStepVolatility(currentVol, previousVol[driverProcessIndex], standardNormalVol, driverProcessIndex, dt);

                            fStateVariableVol[driverProcessIndex].Path().AppendVector(scenarioGrid.T, VectorMath.Sqr(currentVol));
                            previousVol[driverProcessIndex].Assign(currentVol);
                        }
                    }

                    processAsset.AppendVector(scenarioGrid.T, VectorMath.Exp(currentAsset));

                    if (!generator.IsPathDependant)
                    {
                        currentAsset.Clear();
                    }
                    else
                    {
                        // Update asset risk premium adjustment if risk neutral simulation.
                        assetRiskPremium = assetLambda == null ? 0.0 : assetLambda[scenarioGrid.T];
                    }

                    timeStepIndex++;
                }
            }
        }

        /// <summary>
        /// Return the asset price at time t.
        /// </summary>
        public override void GetValue(Vector vout, double t)
        {
            if (t <= 0.0)
            {
                vout.Assign(fPriceFactor.GetQuotedSpotPrice());
            }
            else
            {
                vout.Assign(fPriceFactor.GetQuotedSpotPrice() * fStateVariableAsset.Path()[t]);

                if (GetRiskNeutral() == YesNo.Yes)
                {
                    vout.Assign(vout * CalculateRiskNeutralDrift(fParent.NumScenarios)[t]);
                }
                else
                {
                    vout.MultiplyBy(Math.Exp(fIntegratedDrift[t] * t));
                }
            }
        }

        /// <summary>
        /// Calculate the undiscounted price of a European option at time t for a given strike and tExpiry in the asset modelling currency.
        /// </summary>
        /// <remarks>
        /// Both the option price and the forward are set within the function.
        /// For a call option, sign = +1, for a put option, sign = -1.
        /// </remarks>
        public override void CalculateUndiscountedDomesticEuropeanOptionPrice(Vector vout, Vector forward, double t, Vector spot, Vector strike, double tExpiry, Vector sign, bool inTheMoney)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                var variance = new Vector[fNumProcesses];

                for (int driverProcessIndex = 0; driverProcessIndex < fNumProcesses; driverProcessIndex++)
                    variance[driverProcessIndex] = cache.Get();

                Vector simulatedSpot = cache.Get();

                // Update and store the current state of the variables for the option pricer.
                GetValue(simulatedSpot, t);
                GetVariance(variance, t);

                SetOptionParameters(spot, strike, simulatedSpot);

                // Forward price in the asset domestic currency.
                forward.Assign(spot * fPriceFactor.DomesticCurrencyForwardFactor(t, tExpiry));

                // Set sign to compute the call or put price depending on inTheMoney flag
                sign.AssignConditional(strike > forward, -1.0, 1.0);
                if (!inTheMoney)
                    sign.MultiplyBy(-1.0);

                fCurrentState.Update(tExpiry - t, forward, strike, variance);

                // Calculate the difference between pseudo-probabilities required to compute the option price by numerical integration.
                GetOptionPriceFromPseudoProbabilities(vout, forward, strike, sign, CalcUtils.SMALL, 8);

                vout.AssignConditional(vout > CalcUtils.TINY, vout, CalcUtils.TINY);
            }
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            base.AttachProcesses(riskFactors);

            fNumProcesses = GetNumberOfProcesses();

            // Create a process for each driver.
            fCorrelatedNormalAsset = new CorrelatedNormal[fNumProcesses];
            fCorrelatedNormalVol = new CorrelatedNormal[fNumProcesses];

            fStateVariableVol = new HestonRiskFactorU[fNumProcesses];

            fStateVariableAsset = riskFactors.RegisterFactor<HestonRiskFactorLnS>(fID);

            string idToRegister = fNumProcesses == 1 ? fID.ToString() : ConstFactorIds.F1 + FactorID.CodeSeparator + fID;

            for (int i = 0; i < fNumProcesses; i++)
            {
                fCorrelatedNormalAsset[i] = riskFactors.RegisterCorrelatedNormal(HestonCorrelatedNormalNames.fAssetName + idToRegister);
                fCorrelatedNormalVol[i] = riskFactors.RegisterCorrelatedNormal(HestonCorrelatedNormalNames.fVolName + idToRegister);

                fStateVariableVol[i] = riskFactors.RegisterFactor<HestonRiskFactorU>(idToRegister);

                idToRegister = ConstFactorIds.FactorIdPrefix + (i + 2) + FactorID.CodeSeparator + fID;
            }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (SingleAndMultiFactorHestonAssetPriceModelBase<TCurrentState>)to;
            obj.fNumProcesses = this.fNumProcesses;
        }

        /// <summary>
        /// Number of volatility (and also asset) driver processes.
        /// </summary>
        protected abstract int GetNumberOfProcesses();

        /// <summary>
        /// Set up the time grid from the asset process if not null.
        /// </summary>
        protected override void SetTimeGrid()
        {
            fTimeGrid = fCorrelatedNormalAsset == null ? null : fCorrelatedNormalAsset[0].TimeGrid;
        }

        /// <summary>
        /// Set indicator[i] to 1 when y[i] * z[i] > 0 otherwise set indicator[i] to 0.
        /// </summary>
        protected void SetIndicator(Vector indicator, Vector y, Vector z)
        {
            indicator.Assign(VectorMath.Min(y > 0.0, z > 0.0));                             // y > 0 and z > 0
            indicator.Assign(VectorMath.Max(indicator, VectorMath.Min(y < 0.0, z < 0.0)));  // or y < 0 and z < 0
        }

        /// <summary>
        /// Optional method to perform extra operations on the asset dynamics (e.g. adding a jump).
        /// </summary>
        protected virtual void AdjustAsset(Vector currentAsset, int timeStepIndex, bool stratified, double delta)
        {
        }

        /// <summary>
        /// The option price is the difference between pseudo-probabilities computed by numerical integration 
        /// with a given precision and a maximum number of recursion.
        /// </summary>
        protected abstract void GetOptionPriceFromPseudoProbabilities(Vector vout, Vector forward, Vector strike, Vector sign, double precision, int maxRecursion);

        /// <summary>
        /// Initialise the fields and state variables from properties.
        /// </summary>
        protected abstract void PrepareFieldsAndStateVariables();

        /// <summary>
        /// Get the variance at time t smaller or equal than 0.
        /// </summary>
        protected abstract void GetInitialVariance(Vector[] variance);

        /// <summary>
        /// Get the asset price at the next time step given the current volatility and a standard normal variable.
        /// </summary>
        /// <remarks>
        /// The initial asset price passed as an argument is overwritten and will contain the asset price at the next step.
        /// This method must be called once for each volatility/asset factor process.
        /// </remarks>
        private void GetNextStepAsset(Vector currentAsset, Vector standardNormalDraw, double assetRiskPremium, Vector previousVol, double delta)
        {
            currentAsset.Add((assetRiskPremium * previousVol - 0.5 * VectorMath.Sqr(previousVol)) * delta + previousVol * Math.Sqrt(delta) * standardNormalDraw);
        }

        /// <summary>
        /// Get the volatility at the next time step given the current volatility and a standard normal variable.
        /// </summary>
        /// <remarks>
        /// We use a moment matching approach to determine the mean level of the volatility (factor) process. 
        /// This method must be called once for each volatility factor process.
        /// </remarks>
        private void GetNextStepVolatility(Vector nextVolatility, Vector previousVolatility, Vector standardNormalDraw, int driverProcessIndex, double delta)
        {
            double expFactor = Math.Exp(-fKappaEvolution[driverProcessIndex] * delta);

            nextVolatility.Assign(fThetaEvolution[driverProcessIndex] + expFactor * (previousVolatility * previousVolatility - fThetaEvolution[driverProcessIndex]) - fVolOfVolU[driverProcessIndex] * fVolOfVolU[driverProcessIndex] / fKappaEvolution[driverProcessIndex] * (1.0 - expFactor));
            nextVolatility.AssignConditional(nextVolatility > 0.0, VectorMath.Sqrt(nextVolatility), 0.0);
            nextVolatility.Assign(previousVolatility + 0.5 * fKappaEvolution[driverProcessIndex] / (1.0 - Math.Sqrt(expFactor)) * (nextVolatility - previousVolatility) * delta + fVolOfVolU[driverProcessIndex] * Math.Sqrt(delta) * standardNormalDraw);
        }

        /// <summary>
        /// Get the variance at time t.
        /// </summary>
        private void GetVariance(Vector[] variance, double t)
        {
            if (t <= 0.0)
            {
                GetInitialVariance(variance);
                return;
            }

            for (int i = 0; i < fNumProcesses; i++)
                variance[i].Assign(fStateVariableVol[i].Path()[t]);
        }
    }

    /// <summary>
    /// Base class for Heston Asset Price Model.
    /// </summary>
    [Serializable]
    public abstract class HestonAssetPriceModelBase : SingleAndMultiFactorHestonAssetPriceModelBase<CurrentStateHeston>, ICorrelatedNormalCoefficients, IOverrideCorrelations
    {
        protected HestonAssetPriceModelParameters fModelParameters = new HestonAssetPriceModelParameters();

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (HestonAssetPriceModelBase)to;
            fModelParameters.CopyTo(obj.fModelParameters);
        }

        /// <summary>
        /// Calculate correlated normal coefficients for Heston asset price model.
        /// </summary>
        public void CalculateCoefficients(IStatistics statistics, Type priceFactorType, RiskFactorList modelCorrelatedNormals, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            for (int k = 0; k < modelCorrelatedNormalIndexes.Count; ++k)
            {
                if (coefficientMatrix.ContainsKey(modelCorrelatedNormalIndexes[k]))
                {
                    // Already have coefficient for this driver.
                    continue;
                }

                // Map the underlying asset price factor to the asset price correlated normal's risk factor type.
                if (modelCorrelatedNormals.CorrelatedNormals[k].Key.Contains(HestonCorrelatedNormalNames.fAssetName))
                {
                    List<int> indexes;
                    List<string> points;
                    statistics.FindEntries(priceFactorType.Name, fID, out indexes, out points);

                    if (indexes.Count == 0)
                    {
                        // No statistics for fPriceFactor.
                        return;
                    }

                    // Create a new row for this risk factor.
                    CoefficientRow row = new CoefficientRow(k);
                    coefficientMatrix[k] = row;
                    foreach (int i in indexes)
                    {
                        row[i] = 1;
                    }
                }
            }
        }

        /// <summary>
        /// Override risk factor correlations with any available implied correlations by calling 'setCorrelation'.
        /// </summary>
        public bool OverrideRiskFactorCorrelations(SetCorrelation setCorrelation)
        {
            return setCorrelation(fCorrelatedNormalAsset[0].Key, fCorrelatedNormalVol[0].Key, fModelParameters.Spot_Variance_Correlation);
        }

        /// <summary>
        /// Number of volatility (and also asset) driver processes.
        /// </summary>
        protected override int GetNumberOfProcesses()
        {
            return 1;
        }

        /// <summary>
        /// Initialise the fields and state variables from properties.
        /// </summary>
        protected override void PrepareFieldsAndStateVariables()
        {
            fStateVariableVol[0].SetInitialValue(fModelParameters.Initial_Variance);

            // Set up model parameters depending on risk evolution.
            fKappaEvolution[0] = fModelParameters.Variance_Reversion_Speed;

            if (GetRiskNeutral() == YesNo.Yes)
            {
                // For risk neutral, we shift the model parameters.
                fKappaEvolution[0] -= fModelParameters.Variance_Vol * fModelParameters.Variance_Risk_Premium;
            }

            fThetaEvolution[0] = fModelParameters.Variance_Reversion_Speed * fModelParameters.Variance_Reversion_Level / fKappaEvolution[0];
            fVolOfVolU[0] = 0.5 * fModelParameters.Variance_Vol;
        }

        /// <summary>
        /// Get the variance at time t smaller or equal than 0.
        /// </summary>
        protected override void GetInitialVariance(Vector[] variance)
        {
            variance[0].Assign(fModelParameters.Initial_Variance);
        }

        /// <summary>
        /// The option price is the difference between pseudo-probabilities computed by numerical integration 
        /// with a given precision and a maximum number of recursions.
        /// </summary>
        protected override void GetOptionPriceFromPseudoProbabilities(Vector vout, Vector forward, Vector strike, Vector sign, double precision, int maxRecursion)
        {
            using (var cache = Vector.Cache(fPriceFactor.fParent.NumScenarios))
            {
                Vector integral = cache.Get();
                Vector indicator = cache.Get();

                // We keep track of the elements that are always in the money (cannot be out of the money).
                SetIndicator(indicator, forward, strike);

                fCurrentState.IndexIntegral = 1;
                IntegrationUtils<CurrentStateHeston>.GaussLobattoAdaptiveQuadrature(IntegrandFunction, fCurrentState, integral, 0.0, 1.0, precision, maxRecursion);
                vout.Assign(forward * (sign * 0.5 + integral / Math.PI));

                fCurrentState.IndexIntegral = 0;
                IntegrationUtils<CurrentStateHeston>.GaussLobattoAdaptiveQuadrature(IntegrandFunction, fCurrentState, integral, 0.0, 1.0, precision, maxRecursion);
                vout.Subtract(strike * (sign * 0.5 + integral / Math.PI));

                integral.Assign(VectorMath.Max(sign * (forward - strike), 0.0));

                vout.AssignConditional(indicator, vout, integral);
            }
        }

        /// <summary>
        /// Integrand function for the Heston model needed to compute the quasi-closed form solution for European options.
        /// The current state is passed as a parameter.
        /// </summary>
        /// <remarks>
        /// The integrand function is defined in the interval ]0,1] (a change of variable is performed to avoid integration on an infinite domain).
        /// </remarks>
        private void IntegrandFunction(double omega, CurrentStateHeston currentState, Vector vout)
        {
            if (omega < 0.0 || omega > 1.0)
                throw new ArgumentException("The argument of the integrand function must be in the interval [0,1]");

            // We can extend the definition of the integrand function to f(1) = 0 due to its convergence.
            if (omega == 1.0)
            {
                vout.Assign(0.0);
                return;
            }

            if (omega == 0.0)
            {
                vout.Assign(VectorMath.Log(VectorMath.Max(VectorMath.Abs(currentState.ForwardPrice), CalcUtils.TINY)) - VectorMath.Log(VectorMath.Max(VectorMath.Abs(currentState.Strike), CalcUtils.TINY)));
                return;
            }

            // We are pricing the option so we use Kappa and Theta (not the evolution version).
            double volOfVolSqr = fModelParameters.Variance_Vol * fModelParameters.Variance_Vol;

            // Change of variable u -> u / (1 - u) to integrate on a finite domain.
            double omegaNewVariable = omega / (1.0 - omega);

            // Complex in Numerics assembly defines phase between [-Pi, Pi].
            // Multi valued function are evaluated on the principal branch.
            Complex aComplex = new Complex(-0.5 * omegaNewVariable * omegaNewVariable, omegaNewVariable * (-0.5 + currentState.IndexIntegral));
            Complex bComplex = new Complex(fModelParameters.Variance_Reversion_Speed - fModelParameters.Spot_Variance_Correlation * fModelParameters.Variance_Vol * currentState.IndexIntegral,
                                           -fModelParameters.Spot_Variance_Correlation * fModelParameters.Variance_Vol * omegaNewVariable);

            Complex dComplex      = Complex.Sqrt(bComplex * bComplex - 2 * aComplex * volOfVolSqr);
            Complex rPlusComplex  = Complex.Divide(bComplex + dComplex, volOfVolSqr);
            Complex rMinusComplex = Complex.Divide(bComplex - dComplex, volOfVolSqr);
            Complex gComplex      = Complex.Divide(rMinusComplex, rPlusComplex);

            Complex expTerm = Complex.Exp(-dComplex * currentState.TimeToExpiry);
            Complex c       = Complex.Multiply(fModelParameters.Variance_Reversion_Speed,
                                               rMinusComplex * currentState.TimeToExpiry - 2.0 / volOfVolSqr * Complex.Log((1.0 - gComplex * expTerm) / (1.0 - gComplex)));
            Complex d       = Complex.Divide(rMinusComplex * (1.0 - expTerm), 1.0 - gComplex * expTerm);

            vout.Assign(VectorMath.Exp(c.Real * fModelParameters.Variance_Reversion_Level + d.Real * currentState.Variance[0]) *
                VectorMath.Sin(c.Imaginary * fModelParameters.Variance_Reversion_Level + d.Imaginary * currentState.Variance[0] + omegaNewVariable *
                (VectorMath.Log(VectorMath.Max(VectorMath.Abs(currentState.ForwardPrice), CalcUtils.TINY)) - VectorMath.Log(VectorMath.Max(VectorMath.Abs(currentState.Strike), CalcUtils.TINY)))) / omegaNewVariable);

            // Derivative due to the change of variable.
            vout.Assign(vout / ((1.0 - omega) * (1.0 - omega)));
        }
    }

    /// <summary>
    /// Heston Asset Price Model that stores parameters directly.
    /// </summary>
    [Serializable, DisplayName("Heston Asset Price Model")]
    public class HestonAssetPriceModel : HestonAssetPriceModelBase, IHestonModelParameters, IModelWithDrift
    {
        private readonly VolCurve fDrift = new VolCurve();

        /// <summary>
        /// Mean reversion speed for instantaneous variance.
        /// </summary>
        public double Variance_Reversion_Speed
        {
            get
            {
                return fModelParameters.Variance_Reversion_Speed;
            }
            set
            {
                fModelParameters.Variance_Reversion_Speed = value;
            }
        }

        /// <summary>
        /// Mean reversion level for instantaneous variance.
        /// </summary>
        public double Variance_Reversion_Level
        {
            get
            {
                return fModelParameters.Variance_Reversion_Level;
            }
            set
            {
                fModelParameters.Variance_Reversion_Level = value;
            }
        }

        /// <summary>
        /// Volatility for instantaneous variance.
        /// </summary>
        public double Variance_Vol
        {
            get
            {
                return fModelParameters.Variance_Vol;
            }
            set
            {
                fModelParameters.Variance_Vol = value;
            }
        }

        /// <summary>
        /// Risk premium for instantaneous variance.
        /// </summary>
        public double Variance_Risk_Premium
        {
            get
            {
                return fModelParameters.Variance_Risk_Premium;
            }
            set
            {
                fModelParameters.Variance_Risk_Premium = value;
            }
        }

        /// <summary>
        /// Correlation between the asset price and variance processes.
        /// </summary>
        public double Spot_Variance_Correlation
        {
            get
            {
                return fModelParameters.Spot_Variance_Correlation;
            }
            set
            {
                fModelParameters.Spot_Variance_Correlation = value;
            }
        }

        /// <summary>
        /// Initial Variance.
        /// </summary>
        public double Initial_Variance
        {
            get
            {
                return fModelParameters.Initial_Variance;
            }
            set
            {
                fModelParameters.Initial_Variance = value;
            }
        }

        /// <summary>
        /// Asset drift.
        /// </summary>
        public VolCurve Drift
        {
            get
            {
                return fDrift;
            }
            set
            {
                fDrift.Assign(value);
            }
        }

        /// <summary>
        /// Risk Neutral flag.
        /// </summary>
        public YesNo Risk_Neutral_Drift
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (HestonAssetPriceModel)to;
            obj.Risk_Neutral_Drift = this.Risk_Neutral_Drift;
            obj.Drift        = this.Drift;
            obj.Risk_Premium = this.Risk_Premium;
        }

        /// <inheritdoc />
        public override void Validate(ErrorList errors)
        {
            if (GetRiskNeutral() == YesNo.Yes && Variance_Reversion_Speed - Variance_Vol * Variance_Risk_Premium <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("When simulating for {0} under the risk neutral, Variance_Reversion_Speed - Variance_Vol * Vol_Risk_Premium must be strictly positive.", GetKey()));
        }

        /// <inheritdoc />
        public override VolCurve GetDrift()
        {
            return Drift;
        }

        /// <inheritdoc />
        public override YesNo GetRiskNeutral()
        {
            return Risk_Neutral_Drift;
        }
    }

    /// <summary>
    /// Heston Asset Price Model that reads its parameters from an external <see cref="HestonAssetPriceModelParameters"/> price factor.
    /// The model registers a dependency on this parameters price factor.
    /// </summary>
    [Serializable, DisplayName("Heston Asset Price Model (Implied)")]
    public class HestonAssetPriceModelImplied : HestonAssetPriceModelBase
    {
        /// <inheritdoc />
        public override void RegisterDependent(PriceFactorList list)
        {
            fModelParameters = list.Register<HestonAssetPriceModelParameters>(fID);
        }

        /// <inheritdoc />
        public override VolCurve GetDrift()
        {
            return null;
        }

        /// <inheritdoc />
        public override YesNo GetRiskNeutral()
        {
            return YesNo.Yes;
        }
    }

    /// <summary>
    /// Base class for Heston 2 Factor Asset Price Model.
    /// </summary>
    /// <remarks>
    /// A normally distributed jump can be added to the Asset dynamics.
    /// When it is the case, we get the so-called MSVJY model.
    /// </remarks>
    [Serializable]
    public abstract class Heston2FactorAssetPriceModelBase : SingleAndMultiFactorHestonAssetPriceModelBase<CurrentStateMsvjy>
    {
        protected Heston2FactorAssetPriceModelParameters fModelParameters = new Heston2FactorAssetPriceModelParameters();

        [NonSerialized]
        protected HestonJumpPoissonProcess fPoissonProcess = null;
        [NonSerialized]
        protected CorrelatedNormal fCorrelatedNormalJump = null;
        [NonSerialized]
        protected double fJumpCompensator = 0.0;

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (Heston2FactorAssetPriceModelBase)to;
            fModelParameters.CopyTo(obj.fModelParameters);
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            base.AttachProcesses(riskFactors);
            fCorrelatedNormalJump  = riskFactors.RegisterCorrelatedNormal("HestonNormalProcessX" + FactorID.CodeSeparator + fID);
            fPoissonProcess        = riskFactors.Register<HestonJumpPoissonProcess>(fID);
            fPoissonProcess.Lambda = fModelParameters.Jump_Intensity;
        }

        /// <summary>
        /// Return the asset price at time t.
        /// </summary>
        public override void GetValue(Vector vout, double t)
        {
            base.GetValue(vout, t);

            if (t > 0.0)
            {
                vout.MultiplyBy(Math.Exp(-fModelParameters.Jump_Intensity * fJumpCompensator * t));
            }
        }

        /// <summary>
        /// Number of volatility (and also asset) driver processes.
        /// </summary>
        protected override int GetNumberOfProcesses()
        {
            return 2;
        }

        /// <summary>
        /// Initialise the fields and state variables from properties.
        /// </summary>
        protected override void PrepareFieldsAndStateVariables()
        {
            fStateVariableVol[0].SetInitialValue(fModelParameters.Initial_Variance1);
            fStateVariableVol[1].SetInitialValue(fModelParameters.Initial_Variance2);

            // Set up model parameters depending on risk evolution.
            fKappaEvolution[0] = fModelParameters.Variance1_Reversion_Speed;
            fKappaEvolution[1] = fModelParameters.Variance2_Reversion_Speed;

            if (GetRiskNeutral() == YesNo.Yes)
            {
                // For risk neutral, we shift the model parameters.
                fKappaEvolution[0] -= fModelParameters.Variance1_Vol * fModelParameters.Variance1_Risk_Premium;
                fKappaEvolution[1] -= fModelParameters.Variance2_Vol * fModelParameters.Variance2_Risk_Premium;
            }

            fThetaEvolution[0] = fKappaEvolution[0] > 0.0 ? fModelParameters.Variance1_Reversion_Speed * fModelParameters.Variance1_Reversion_Level / fKappaEvolution[0] : 0.0;
            fThetaEvolution[1] = fKappaEvolution[1] > 0.0 ? fModelParameters.Variance2_Reversion_Speed * fModelParameters.Variance2_Reversion_Level / fKappaEvolution[1] : 0.0;

            fVolOfVolU[0] = 0.5 * fModelParameters.Variance1_Vol;
            fVolOfVolU[1] = 0.5 * fModelParameters.Variance2_Vol;

            fJumpCompensator = Math.Exp(fModelParameters.Normal_Jump_Mean + 0.5 * fModelParameters.Normal_Jump_Vol * fModelParameters.Normal_Jump_Vol) - 1.0;
        }

        /// <summary>
        /// Get the variance at time t smaller or equal than 0.
        /// </summary>
        protected override void GetInitialVariance(Vector[] variance)
        {
            variance[0].Assign(fModelParameters.Initial_Variance1);
            variance[1].Assign(fModelParameters.Initial_Variance2);
        }

        /// <summary>
        /// The option price is the difference between pseudo-probabilities computed by numerical integration 
        /// with a given precision and a maximum number of recursions.
        /// </summary>
        /// <remarks>
        /// This method calculates both call and put prices for each scenario (if at least one put/call price is
        /// required). This may sound very expensive, but it is more efficient than passing a sign to the low level integral
        /// since all the operations in the complex plane (of the complex integral) would then be operations on Vectors of Complex...
        /// </remarks>
        protected override void GetOptionPriceFromPseudoProbabilities(Vector vout, Vector forward, Vector strike, Vector sign, double precision, int maxRecursion)
        {
            using (var cache = Vector.Cache(fPriceFactor.fParent.NumScenarios))
            {
                Vector callPrice = cache.Get();
                Vector putPrice = cache.Get();
                Vector indicator = cache.Get();

                // We keep track of the elements that are always in the money (cannot be out of the money).
                SetIndicator(indicator, forward, strike);

                double res = 0.0;
                if (sign.AllElementsTheSame(out res))
                {
                    if (res == 1.0)
                    {
                        GetEuropeanOptionPrice(callPrice, strike, 1, precision, maxRecursion);
                        vout.Assign(callPrice);
                    }
                    else
                    {
                        GetEuropeanOptionPrice(putPrice, strike, -1, precision, maxRecursion);
                        vout.Assign(putPrice);
                    }
                }
                else
                {
                    GetEuropeanOptionPrice(callPrice, strike, 1, precision, maxRecursion);
                    GetEuropeanOptionPrice(putPrice, strike, -1, precision, maxRecursion);
                    vout.AssignConditional(sign > 0.0, callPrice, putPrice);
                }

                callPrice.Assign(VectorMath.Max(sign * (forward - strike), 0.0));

                vout.AssignConditional(indicator, vout, callPrice);
            }
        }

        /// <summary>
        /// Add a jump in the asset dynamics. The jump size is normally distributed.
        /// </summary>
        protected override void AdjustAsset(Vector currentAsset, int timeStepIndex, bool stratified, double delta)
        {
            Debug.Assert(timeStepIndex > 0, "The index corresponding to the time step must be at least equal to 1.");

            using (var cache = Vector.CacheLike(currentAsset))
            {
                Vector jumpNormalProcess = cache.Get(fCorrelatedNormalJump.Normals.Y[stratified ? 0 : timeStepIndex]);
                Vector poissonProcess = cache.Get(fPoissonProcess.Path().Y[timeStepIndex] - fPoissonProcess.Path().Y[stratified ? 0 : timeStepIndex - 1]);

                currentAsset.Add(poissonProcess * fModelParameters.Normal_Jump_Mean + VectorMath.Sqrt(poissonProcess) * fModelParameters.Normal_Jump_Vol * jumpNormalProcess);
            }
        }

        /// <summary>
        /// Get the pseudo probability needed to compute the quasi-closed form solution for European option prices.
        /// </summary>
        private void GetPseudoProbability(Vector vout, double precision, int maxRecursion)
        {
            using (var cache = Vector.Cache(fPriceFactor.fParent.NumScenarios))
            {
                Vector integral = cache.Get();
                Vector valueFunction = cache.Get();

                PsiFunction(fCurrentState.RealA, fCurrentState, valueFunction, integral);
                IntegrationUtils<CurrentStateMsvjy>.GaussLobattoAdaptiveQuadrature(IntegrandFunction, fCurrentState, integral, CalcUtils.TINY, 1.0, precision, maxRecursion);
                vout.Assign(valueFunction * 0.5 - integral / Math.PI);
            }
        }

        /// <summary>
        /// Get the European price under MSVJY from a quasi-closed form solution.
        /// </summary>
        /// <remarks> Sign is equal to 1 for a call and -1 for a put.</remarks>
        private void GetEuropeanOptionPrice(Vector vout, Vector strike, int sign, double precision, int maxRecursion)
        {
            Debug.Assert(sign == -1 || sign == 1, "sign can only be equal to -1 (put) or 1 (call).");

            using (var cache = Vector.Cache(fPriceFactor.fParent.NumScenarios))
            {
                Vector pseudoProbability = cache.Get();

                // Internally, imaginaryB is equal to -1 for a call and 1 for a put.
                fCurrentState.ImaginaryB = -sign;

                fCurrentState.RealA = 0;
                GetPseudoProbability(pseudoProbability, precision, maxRecursion);
                vout.Assign(fCurrentState.ImaginaryB * strike * pseudoProbability);

                fCurrentState.RealA = 1;
                GetPseudoProbability(pseudoProbability, precision, maxRecursion);
                vout.Add(-fCurrentState.ImaginaryB * pseudoProbability);
            }
        }

        /// <summary>
        /// Integrand function for the MSVJY model needed to compute the pseudo probabilities for European options quasi-closed form.
        /// The current state is passed as a parameter.
        /// </summary>
        /// <remarks>
        /// The integrand function is defined in the interval ]0,1] (a change of variable is performed to avoid integration on an infinite domain).
        /// </remarks>
        private void IntegrandFunction(double omega, CurrentStateMsvjy currentState, Vector vout)
        {
            if (omega <= 0.0 || omega > 1.0)
                throw new ArgumentException("The argument of the integrand function must be in the interval ]0,1]");

            // We can extend the definition of the integrand function to f(1) = 0 due to its convergence.
            if (omega == 1.0)
            {
                vout.Assign(0.0);
                return;
            }

            double omegaNewVariable = omega / (1.0 - omega);

            using (var cache = Vector.CacheLike(vout))
            {
                Vector resReal = cache.Get();
                Vector resImaginary = cache.Get();
                Vector logStrike = cache.Get(VectorMath.Log(VectorMath.Max(VectorMath.Abs(currentState.Strike), CalcUtils.TINY)));

                var uComplex = new Complex(currentState.RealA, currentState.ImaginaryB * omegaNewVariable);

                PsiFunction(uComplex, currentState, resReal, resImaginary);

                vout.AssignElements(i => ((resImaginary[i] * Math.Cos(omegaNewVariable * currentState.ImaginaryB * logStrike[i]) - resReal[i] * Math.Sin(omegaNewVariable * currentState.ImaginaryB * logStrike[i])) / omegaNewVariable));
            }

            // Derivative due to the change of variable.
            vout.Assign(vout / ((1.0 - omega) * (1.0 - omega)));
        }

        /// <summary>
        /// Intermediate function needed to calculate the pseudo probabilities.
        /// </summary>
        private void PsiFunction(Complex uComplex, CurrentStateMsvjy currentState, Vector voutReal, Vector voutImaginary)
        {
            double volOfVolSqrFactor1 = fModelParameters.Variance1_Vol * fModelParameters.Variance1_Vol;
            double volOfVolSqrFactor2 = fModelParameters.Variance2_Vol * fModelParameters.Variance2_Vol;

            Complex aComplex = Complex.Multiply(uComplex, 1.0 - uComplex);

            Complex bComplexFactor1 = Complex.Subtract(uComplex * fModelParameters.Variance1_Spot_Correlation * fModelParameters.Variance1_Vol, fModelParameters.Variance1_Reversion_Speed);
            Complex bComplexFactor2 = Complex.Subtract(uComplex * fModelParameters.Variance2_Spot_Correlation * fModelParameters.Variance2_Vol, fModelParameters.Variance2_Reversion_Speed);

            Complex gammaFactor1 = Complex.Sqrt(bComplexFactor1 * bComplexFactor1 + aComplex * volOfVolSqrFactor1);
            Complex gammaFactor2 = Complex.Sqrt(bComplexFactor2 * bComplexFactor2 + aComplex * volOfVolSqrFactor2);

            Complex expTermFactor1 = Complex.Subtract(1.0, Complex.Exp(-gammaFactor1 * currentState.TimeToExpiry));
            Complex expTermFactor2 = Complex.Subtract(1.0, Complex.Exp(-gammaFactor2 * currentState.TimeToExpiry));

            Complex gammaPlusbFactor1 = Complex.Add(gammaFactor1, bComplexFactor1);
            Complex gammaPlusbFactor2 = Complex.Add(gammaFactor2, bComplexFactor2);

            Complex betaFactor1 = Complex.Divide(-aComplex * expTermFactor1, 2.0 * gammaFactor1 - gammaPlusbFactor1 * expTermFactor1);
            Complex betaFactor2 = Complex.Divide(-aComplex * expTermFactor2, 2.0 * gammaFactor2 - gammaPlusbFactor2 * expTermFactor2);

            Complex alphaJ = fModelParameters.Jump_Intensity * currentState.TimeToExpiry * (Complex.Exp(uComplex * fModelParameters.Normal_Jump_Mean + uComplex * uComplex * 0.5 * fModelParameters.Normal_Jump_Vol * fModelParameters.Normal_Jump_Vol) - (1 + uComplex * fJumpCompensator));

            // There is no constraint on the number of volatility factors in this function. It supports a deterministic (or null) factor process.
            Complex alphaFactor1 = volOfVolSqrFactor1 == 0.0 ? 0.0 : -fModelParameters.Variance1_Reversion_Speed * fModelParameters.Variance1_Reversion_Level / volOfVolSqrFactor1 * Complex.Add(gammaPlusbFactor1 * currentState.TimeToExpiry, 2.0 * Complex.Log(1.0 - gammaPlusbFactor1 * expTermFactor1 * 0.5 / gammaFactor1));
            Complex alphaFactor2 = volOfVolSqrFactor2 == 0.0 ? 0.0 : -fModelParameters.Variance2_Reversion_Speed * fModelParameters.Variance2_Reversion_Level / volOfVolSqrFactor2 * Complex.Add(gammaPlusbFactor2 * currentState.TimeToExpiry, 2.0 * Complex.Log(1.0 - gammaPlusbFactor2 * expTermFactor2 * 0.5 / gammaFactor2));

            for (int i = 0; i < voutReal.Count; i++)
            {
                Complex res = Complex.Exp(uComplex * Math.Log(Math.Max(Math.Abs(currentState.ForwardPrice[i]), CalcUtils.TINY)) + alphaFactor1 + alphaFactor2 + alphaJ + betaFactor1 * currentState.Variance[0][i] + betaFactor2 * currentState.Variance[1][i]);
                voutReal[i] = res.Real;
                voutImaginary[i] = res.Imaginary;
            }

            voutReal.PostLoop();
            voutImaginary.PostLoop();
        }
    }

    /// <summary>
    /// Heston 2 Factor Asset Price Model that stores parameters directly.
    /// </summary>
    [Serializable, DisplayName("Heston 2 Factor Asset Price Model")]
    public class Heston2FactorAssetPriceModel : Heston2FactorAssetPriceModelBase
    {
        private readonly VolCurve fDrift = new VolCurve();

        /// <summary>
        /// Mean reversion speed for first factor instantaneous variance.
        /// </summary>
        public double Variance1_Reversion_Speed
        {
            get
            {
                return fModelParameters.Variance1_Reversion_Speed;
            }
            set
            {
                fModelParameters.Variance1_Reversion_Speed = value;
            }
        }

        /// <summary>
        /// Mean reversion speed for second factor instantaneous variance.
        /// </summary>
        public double Variance2_Reversion_Speed
        {
            get
            {
                return fModelParameters.Variance2_Reversion_Speed;
            }
            set
            {
                fModelParameters.Variance2_Reversion_Speed = value;
            }
        }

        /// <summary>
        /// Mean reversion level for first factor instantaneous variance.
        /// </summary>
        public double Variance1_Reversion_Level
        {
            get
            {
                return fModelParameters.Variance1_Reversion_Level;
            }
            set
            {
                fModelParameters.Variance1_Reversion_Level = value;
            }
        }

        /// <summary>
        /// Mean reversion level for second factor instantaneous variance.
        /// </summary>
        public double Variance2_Reversion_Level
        {
            get
            {
                return fModelParameters.Variance2_Reversion_Level;
            }
            set
            {
                fModelParameters.Variance2_Reversion_Level = value;
            }
        }

        /// <summary>
        /// Volatility for first factor instantaneous variance.
        /// </summary>
        public double Variance1_Vol
        {
            get
            {
                return fModelParameters.Variance1_Vol;
            }
            set
            {
                fModelParameters.Variance1_Vol = value;
            }
        }

        /// <summary>
        /// Volatility for second factor instantaneous variance.
        /// </summary>
        public double Variance2_Vol
        {
            get
            {
                return fModelParameters.Variance2_Vol;
            }
            set
            {
                fModelParameters.Variance2_Vol = value;
            }
        }

        /// <summary>
        /// Risk premium for first factor instantaneous variance.
        /// </summary>
        public double Variance1_Risk_Premium
        {
            get
            {
                return fModelParameters.Variance1_Risk_Premium;
            }
            set
            {
                fModelParameters.Variance1_Risk_Premium = value;
            }
        }

        /// <summary>
        /// Risk premium for second factor instantaneous variance.
        /// </summary>
        public double Variance2_Risk_Premium
        {
            get
            {
                return fModelParameters.Variance2_Risk_Premium;
            }
            set
            {
                fModelParameters.Variance2_Risk_Premium = value;
            }
        }

        /// <summary>
        /// Correlation between asset price and first factor variance processes.
        /// </summary>
        public double Variance1_Spot_Correlation
        {
            get
            {
                return fModelParameters.Variance1_Spot_Correlation;
            }
            set
            {
                fModelParameters.Variance1_Spot_Correlation = value;
            }
        }

        /// <summary>
        /// Correlation between asset price and second factor variance processes.
        /// </summary>
        public double Variance2_Spot_Correlation
        {
            get
            {
                return fModelParameters.Variance2_Spot_Correlation;
            }
            set
            {
                fModelParameters.Variance2_Spot_Correlation = value;
            }
        }

        /// <summary>
        /// Initial first factor variance.
        /// </summary>
        public double Initial_Variance1
        {
            get
            {
                return fModelParameters.Initial_Variance1;
            }
            set
            {
                fModelParameters.Initial_Variance1 = value;
            }
        }

        /// <summary>
        /// Initial second factor variance.
        /// </summary>
        public double Initial_Variance2
        {
            get
            {
                return fModelParameters.Initial_Variance2;
            }
            set
            {
                fModelParameters.Initial_Variance2 = value;
            }
        }

        /// <summary>
        /// Mean of the normal variable associated with the jump.
        /// </summary>
        public double Normal_Jump_Mean
        {
            get
            {
                return fModelParameters.Normal_Jump_Mean;
            }
            set
            {
                fModelParameters.Normal_Jump_Mean = value;
            }
        }

        /// <summary>
        /// Volatility of the normal variable associated with the jump.
        /// </summary>
        public double Normal_Jump_Vol
        {
            get
            {
                return fModelParameters.Normal_Jump_Vol;
            }
            set
            {
                fModelParameters.Normal_Jump_Vol = value;
            }
        }

        /// <summary>
        /// Intensity of the jump.
        /// </summary>
        public double Jump_Intensity
        {
            get
            {
                return fModelParameters.Jump_Intensity;
            }
            set
            {
                fModelParameters.Jump_Intensity = value;
            }
        }

        /// <summary>
        /// Asset drift.
        /// </summary>
        public VolCurve Drift
        {
            get
            {
                return fDrift;
            }
            set
            {
                fDrift.Assign(value);
            }
        }

        /// <summary>
        /// Risk Neutral flag.
        /// </summary>
        public YesNo Risk_Neutral_Drift
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (Heston2FactorAssetPriceModel)to;
            obj.Drift = this.Drift;
            obj.Risk_Neutral_Drift = this.Risk_Neutral_Drift;
        }

        /// <inheritdoc />
        public override void Validate(ErrorList errors)
        {
            if (GetRiskNeutral() == YesNo.Yes && Variance1_Reversion_Speed - Variance1_Vol * Variance1_Risk_Premium <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("When simulating for {0} under the risk neutral, Variance1_Reversion_Speed - Variance1_Vol * Variance1_Risk_Premium must be strictly positive.", GetKey()));

            if (GetRiskNeutral() == YesNo.Yes && Variance2_Reversion_Speed - Variance2_Vol * Variance2_Risk_Premium <= 0.0)
                errors.Add(ErrorLevel.Error, string.Format("When simulating for {0} under the risk neutral, Variance2_Reversion_Speed - Variance2_Vol * Variance2_Risk_Premium must be strictly positive.", GetKey()));
        }

        /// <inheritdoc />
        public override VolCurve GetDrift()
        {
            return Drift;
        }

        /// <inheritdoc />
        public override YesNo GetRiskNeutral()
        {
            return Risk_Neutral_Drift;
        }
    }

    /// <summary>
    /// Heston 2 Factor Asset Price Model that reads its parameters from an external <see cref="Heston2FactorAssetPriceModelParameters"/> price factor.
    /// The model registers a dependency on this parameters price factor.
    /// </summary>
    [Serializable, DisplayName("Heston 2 Factor Asset Price Model (Implied)")]
    public class Heston2FactorAssetPriceModelImplied : Heston2FactorAssetPriceModelBase
    {
        /// <inheritdoc />
        public override void RegisterDependent(PriceFactorList list)
        {
            fModelParameters = list.Register<Heston2FactorAssetPriceModelParameters>(fID);
        }

        /// <inheritdoc />
        public override VolCurve GetDrift()
        {
            return null;
        }

        /// <inheritdoc />
        public override YesNo GetRiskNeutral()
        {
            return YesNo.Yes;
        }
    }

    /// <summary>
    /// Base class for all Spot Price Stochastic Volatility models for volatility price factor.
    /// The factor is an empty shell that only enables the spot price vol model to be linked to a spot price factor.
    /// </summary>
    [Serializable]
    public abstract class SvSpotProcessVolModel : SpotProcessVolModel
    {
        /// <summary>
        /// Register dependent price factors for the model.
        /// </summary>
        public override void RegisterDependent(PriceFactorList list)
        {
            base.RegisterDependent(list);

            // Register the spot as a dependent factor
            fPriceFactor.RegisterSpotPrice(list);
        }

        /// <summary>
        /// The model is an empty shell with no parameters so remove the warning about default parameters.
        /// </summary>
        public override bool PopulateWithDefaults(MarketDataContainer marketData, ErrorList errors)
        {
            return false;
        }
    }

    /// <summary>
    /// Base class for Asset Price Stochastic Volatility models for asset volatility price factor.
    /// </summary>
    [Serializable]
    public abstract class SvAssetPriceVolModel : SvSpotProcessVolModel, IAssetPriceVolModel
    {
        protected IAssetPrice fAssetFactor = null;
        protected IStochasticVolatilityModel fAssetModel = null;

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (SvAssetPriceVolModel)to;

            // Properties

            // Fields
            obj.fAssetFactor = this.fAssetFactor;
            obj.fAssetModel = this.fAssetModel;
        }

        /// <summary>
        /// Prepare the model by retrieving the asset price factor and model.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);

            fAssetFactor = fPriceFactor.GetAssetPrice(factors);

            if (fAssetFactor == null)
            {
                throw new AnalyticsException(string.Format(CultureInfo.InvariantCulture, "Unregistered asset price for {0} {1}", fPriceFactor.GetType().Name, fPriceFactor.GetID()));
            }

            // Validation cannot be performed in Validate(...) because the price factor list and models have not been set yet.
            // Retrieve the asset price model
            fAssetModel = fAssetFactor.GetPriceModel() as IStochasticVolatilityModel;

            // Asset price model must be a stochastic volatility model
            if (fAssetModel == null)
            {
                throw new AnalyticsException(string.Format(CultureInfo.InvariantCulture, "{0} {1} requires {2} {3} to be simulated by a stochastic volatility model.", GetType().Name, fPriceFactor.GetID(), fAssetFactor.GetType().Name, fAssetFactor.GetID()));
            }

            // Check asset vol currency is the same as the asset price modelling currency
            if (fAssetFactor.ParentCurrency() != fID.ToCode(fID.Count - 1, fID.Count))
            {
                throw new AnalyticsException(string.Format(CultureInfo.InvariantCulture, "Currency for {0} {1} must be the same as {2} {3} modelling currency {4}.", fPriceFactor.GetType().Name, fPriceFactor.GetID(), fAssetFactor.GetType().Name, fAssetFactor.GetID(), fAssetFactor.ParentCurrency()));
            }
        }

        /// <summary>
        /// Get volatility at time t for tExpiry and a given strike.
        /// </summary>
        public virtual void GetValue(Vector volatility, double t, Vector spot, Vector strike, double tExpiry)
        {
            if ((t <= 0.0) || (tExpiry - t <= 0.0))
            {
                SpotProcessVol.SurfaceValue(volatility, fPriceFactor.GetSurface(), fPriceFactor.GetAtmVol(), fPriceFactor.GetSmile(), t, spot, strike, tExpiry);
                return;
            }

            fAssetModel.GetSimulatedVolatility(volatility, t, spot, strike, tExpiry);
        }
    }

    /// <summary>
    /// Base class for FX Stochastic Volatility models for FX Vol price factor.
    /// Cross smile are calculated using triangle rule.
    /// </summary>
    [Serializable]
    public abstract class SvFXVolModel : SvSpotProcessVolModel, IFXVolModel
    {
        protected List<string> fCurrencySet0 = null;
        protected List<string> fCurrencySet1 = null;

        [NonSerialized] protected List<IStochasticVolatilityModel> fModels0 = null;
        [NonSerialized] protected List<IStochasticVolatilityModel> fModels1 = null;

        [NonSerialized] protected List<CorrelationHelper> fCorrelation0 = null;
        [NonSerialized] protected List<CorrelationHelper> fCorrelation1 = null;
        [NonSerialized] protected CorrelationHelper fCorrelationFx0Fx1 = null;

        /// <summary>
        /// Default constructor.
        /// </summary>
        protected SvFXVolModel()
        {
            fCurrencySet0 = new List<string>();
            fCurrencySet1 = new List<string>();
        }

        /// <summary>
        /// Initialise lists of dependent currencies from the price factor list needed to retrieve the currency pair fxRateId0.fxRateId1.
        /// Validate FxRate price factors set up first.
        /// </summary>
        /// <param name="factors">Price factor list.</param>
        /// <param name="fxRateId0">Foreign currency string.</param>
        /// <param name="fxRateId1">Domestic currency string.</param>
        /// <param name="currencies0">List storing currencies needed to convert fxRateId0 to first common currency between 
        /// fxRateId0 and fxRateId1 (by default the base currency).</param>
        /// <param name="currencies1">List storing currencies needed to convert fxRateId1 to first common currency between 
        /// fxRateId0 and fxRateId1 (by default the base currency).</param>
        /// <remarks>
        /// FxRate price factors must be set up to in such as way that it's always possible to convert the FxRate to base currency 
        /// (no circular references).  Although it's possible to convert each currency back to base currency to retrieve the cross 
        /// rate, it may not be the most efficient way hence with the algorithm searches for the common currency called reference 
        /// currency with the smaller number of transitions.
        /// </remarks>
        public static bool InitialiseFXRateDependencies(PriceFactorList factors, string fxRateId0, string fxRateId1, ref List<string> currencies0, ref List<string> currencies1)
        {
            IFxRate fxRate0 = factors.RegisterInterface<IFxRate>(fxRateId0);
            IFxRate fxRate1 = factors.RegisterInterface<IFxRate>(fxRateId1);

            HashSet<string> currencySet0 = new HashSet<string>();
            HashSet<string> currencySet1 = new HashSet<string>();

            // Validate FX Rate set up
            if (!FxRate.ValidateCurrencies(fxRate0, currencySet0, factors) || !FxRate.ValidateCurrencies(fxRate1, currencySet1, factors))
            {
                return false;
            }

            currencies0 = currencySet0.ToList();
            currencies1 = currencySet1.ToList();

            currencies0.Add(factors.BaseCcyCode);
            currencies1.Add(factors.BaseCcyCode);

            // Optimise by removing unnecessary conversion step
            SearchCommonFXRateInSet(currencies0, currencies1);

            return true;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (SvFXVolModel)to;

            // Properties

            // Fields
            obj.fCurrencySet0 = this.fCurrencySet0;
            obj.fCurrencySet1 = this.fCurrencySet1;
        }

        /// <summary>
        /// Register dependent price factors for the model.
        /// </summary>
        public override void RegisterDependent(PriceFactorList factors)
        {
            base.RegisterDependent(factors);

            // Validate and register currencies
            if (!InitialiseFXRateDependencies(factors, fID[0], fID[1], ref fCurrencySet0, ref fCurrencySet1))
            {
                throw new AnalyticsException(string.Format("Circular references in specification of domestic currencies starting for {0}. ", Description()));
            }

            // Register correlations
            if (fCurrencySet0.Count > 1 && fCurrencySet1.Count > 1)
            {
                // Register correlation between ID[0].REFERENCECCY and REFERENCECCY.ID[1]
                string referenceCurrency = fCurrencySet0[fCurrencySet0.Count - 1];
                CorrelationHelper.Register(factors, typeof(IFxRate), fCurrencySet0[0], referenceCurrency, typeof(IFxRate), referenceCurrency, fCurrencySet1[0]);
            }

            RegisterCorrelationsOnList(factors, fCurrencySet0);
            RegisterCorrelationsOnList(factors, fCurrencySet1);
        }

        /// <summary>
        /// Prepare factors.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);

            if (!InitialiseFXRateDependencies(factors, fID[0], fID[1], ref fCurrencySet0, ref fCurrencySet1))
            {
                throw new AnalyticsException(string.Format("Circular references in specification of domestic currencies starting for {0}. ", Description()));
            }

            if (fCurrencySet0.Count > 1 && fCurrencySet1.Count > 1)
            {
                // Get correlation between ID[0].REFERENCECCY and ID[1].REFERENCECCY
                string referenceCurrency = fCurrencySet0[fCurrencySet0.Count - 1];
                fCorrelationFx0Fx1 = CorrelationHelper.Get(factors, typeof(IFxRate), fCurrencySet0[0], referenceCurrency, typeof(IFxRate), referenceCurrency, fCurrencySet1[0]);
            }

            fModels0 = new List<IStochasticVolatilityModel>();
            fModels1 = new List<IStochasticVolatilityModel>();
            fCorrelation0 = new List<CorrelationHelper>();
            fCorrelation1 = new List<CorrelationHelper>();

            // Retrieve FX rate models
            GetPriceModelsAndCorrelationsOnList(factors, fCurrencySet0, fCorrelation0, fModels0, false);
            GetPriceModelsAndCorrelationsOnList(factors, fCurrencySet1, fCorrelation1, fModels1, true);
        }

        /// <summary>
        /// Get volatility at time t for tExpiry and a given strike.
        /// </summary>
        public virtual void GetValue(Vector volatility, double t, Vector spot, Vector strike, double tExpiry)
        {
            if ((t <= 0.0) || (tExpiry - t <= 0.0))
            {
                SpotProcessVol.SurfaceValue(volatility, fPriceFactor.GetSurface(), fPriceFactor.GetAtmVol(), fPriceFactor.GetSmile(), t, spot, strike, tExpiry);
                return;
            }

            GetImpliedVolatilityByTriangleRule(volatility, t, spot, strike, tExpiry);
        }

        /// <summary>
        /// Trim any unnecessary currencies from currencySet0 and currencySet1 
        /// after the first common currency called reference currency. 
        /// </summary>
        private static void SearchCommonFXRateInSet(List<string> currencySet0, List<string> currencySet1)
        {
            int index1 = 0;

            while (index1 < currencySet1.Count)
            {
                int indexResult0 = currencySet0.IndexOf(currencySet1[index1]);

                if (indexResult0 >= 0)
                {
                    // Remove elements in currencySet0 from indexResult0 + 1 to the end
                    indexResult0++;
                    currencySet0.RemoveRange(indexResult0, currencySet0.Count - indexResult0);

                    // Remove elements in currencySet1 from index1 + 1 to the end
                    index1++;
                    currencySet1.RemoveRange(index1, currencySet1.Count - index1);
                }

                ++index1;
            }
        }

        /// <summary>
        /// Register correlations for a list of currencies.
        /// </summary>
        private void RegisterCorrelationsOnList(PriceFactorList factors, List<string> currencies)
        {
            if (currencies.Count <= 2)
                return;

            string referenceCurrency = currencies[currencies.Count - 1];

            for (int i = 0; i < currencies.Count - 2; ++i)
            {
                // Order of registration doesn't matter here
                CorrelationHelper.Register(factors, typeof(IFxRate), currencies[i], currencies[i + 1], typeof(IFxRate), currencies[i + 1], referenceCurrency);
            }
        }

        /// <summary>
        /// Get correlations and stochastic volatility price models for a list of currencies.
        /// </summary>
        private void GetPriceModelsAndCorrelationsOnList(PriceFactorList factors, List<string> currencies, List<CorrelationHelper> correlations, List<IStochasticVolatilityModel> models, bool inverseFX)
        {
            if (currencies.Count <= 1)
                return;

            string referenceCurrency = currencies[currencies.Count - 1];

            for (int i = 0; i < currencies.Count - 2; ++i)
            {
                IStochasticVolatilityModel fxModel = factors.GetInterface<IFxRate>(currencies[i]).GetPriceModel() as IStochasticVolatilityModel;
                if (fxModel != null)
                {
                    models.Add(fxModel);
                }
                else
                {
                    throw new AnalyticsException(string.Format("Dependent price model for {0} {1} must be set to a stochastic volatility model for {2}. ", factors.GetInterface<IFxRate>(currencies[i]).GetType().Name, factors.GetInterface<IFxRate>(currencies[i]).GetID(), Description()));
                }

                correlations.Add(inverseFX ? CorrelationHelper.Get(factors, typeof(IFxRate), referenceCurrency, currencies[i + 1], typeof(IFxRate), currencies[i + 1], currencies[i])
                                     : CorrelationHelper.Get(factors, typeof(IFxRate), currencies[i], currencies[i + 1], typeof(IFxRate), currencies[i + 1], referenceCurrency));
            }

            IStochasticVolatilityModel fxModelLast = factors.GetInterface<IFxRate>(currencies[currencies.Count - 2]).GetPriceModel() as IStochasticVolatilityModel;
            if (fxModelLast != null)
            {
                models.Add(fxModelLast);
            }
            else
            {
                throw new AnalyticsException(string.Format("Dependent price model for {0} {1} must be set to a stochastic volatility model for {2}. ", factors.GetInterface<IFxRate>(currencies[currencies.Count - 2]).GetType().Name, factors.GetInterface<IFxRate>(currencies[currencies.Count - 2]).GetID(), Description()));
            }
        }

        /// <summary>
        /// Calculate implied volatility using the triangle rule at time t and tExpiry for a given spot and strike.
        /// </summary>
        private void GetImpliedVolatilityByTriangleRule(Vector volatility, double t, Vector spot, Vector strike, double tExpiry)
        {
            using (var cache = Vector.CacheLike(volatility))
            {
                Vector volatility0 = cache.Get();
                Vector volatility1 = cache.Get();

                // Calculate volatility for ID[0].REFERENCECCY
                ApplyTriangleRule(volatility0, t, spot, strike, tExpiry, fModels0, fCorrelation0);

                // Calculate volatility for REFERENCECCY.ID[1] (inverse spot and strike)
                ApplyTriangleRule(volatility1, t, strike, spot, tExpiry, fModels1, fCorrelation1);

                // Calculate volatility for ID[0].ID[1], 
                if (fModels0.Count > 0 && fModels1.Count > 0)
                {
                    // Applying triangle via REFERENCECCY
                    volatility.Assign(volatility0 * volatility0 + volatility1 * volatility1 + 2.0 * fCorrelationFx0Fx1.Get(t) * volatility0 * volatility1);
                    volatility.AssignSqrt(volatility);
                }
                else
                {
                    // REFERENCECCY is either ID[0] or ID[1]
                    volatility.Assign(fModels0.Count > 0 ? volatility0 : volatility1);
                }
            }
        }

        /// <summary>
        /// Calculate the cross volatility using the triangle rule for the list of stochastic volatility models passed.
        /// </summary>
        private void ApplyTriangleRule(Vector volatilityAC, double t, Vector spot, Vector strike, double tExpiry, List<IStochasticVolatilityModel> models, List<CorrelationHelper> correlationSet)
        {
            if (models.Count <= 0)
            {
                // No model passed so no need to calculate a volatility
                return;
            }

            using (var cache = Vector.CacheLike(volatilityAC))
            {
                Vector volatilityAB = cache.Get();
                Vector correlationAC = cache.Get();

                // Initialise with implied volatility of the last model passed as argument
                models[models.Count - 1].GetSimulatedVolatility(volatilityAC, t, spot, strike, tExpiry);

                for (int i = models.Count - 2; i >= 0; --i)
                {
                    // Get implied volatility
                    models[i].GetSimulatedVolatility(volatilityAB, t, spot, strike, tExpiry);

                    // Get correlation
                    correlationSet[i].GetValue(correlationAC, t);

                    // Triangle rule
                    volatilityAC.Assign(volatilityAB * volatilityAB + volatilityAC * volatilityAC + 2.0 * correlationAC * volatilityAB * volatilityAC);

                    volatilityAC.AssignSqrt(volatilityAC);
                }
            }
        }
    }

    /// <summary>
    /// Heston Model for Asset Price Vol.
    /// </summary>
    [Serializable, DisplayName("Asset Price Volatility Heston Model")]
    public class HestonAssetPriceVolModel : SvAssetPriceVolModel
    {
        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            base.AttachProcesses(riskFactors);

            // Attach the variance risk factors so the correlation calibration works as if the price model was a single factor.
            riskFactors.RegisterCorrelatedNormal(HestonCorrelatedNormalNames.fVolName + fID[0]);
        }
    }

    /// <summary>
    /// Heston Model for FX Vol.
    /// </summary>
    [Serializable, DisplayName("FX Volatility Heston Model")]
    public class HestonFXVolModel : SvFXVolModel
    {
        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            base.AttachProcesses(riskFactors);

            // Attach the variance risk factors so the correlation calibration works as if the price model was a single factor.
            riskFactors.RegisterCorrelatedNormal(HestonCorrelatedNormalNames.fVolName + fID[0]);
        }
    }

    /// <summary>
    /// MSVJY model for Asset Price Vol.
    /// </summary>
    [Serializable, DisplayName("Asset Price Volatility Heston 2 Factor Model")]
    public class Heston2FactorAssetPriceVolModel : SvAssetPriceVolModel
    {
    }

    /// <summary>
    /// MSVJY model for FX Vol.
    /// </summary>
    [Serializable, DisplayName("FX Volatility Heston 2 Factor Model")]
    public class Heston2FactorFXVolModel : SvFXVolModel
    {
    }
}
