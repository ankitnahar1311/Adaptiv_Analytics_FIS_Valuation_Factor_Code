/// <author>
/// Justin Chan, Philip Koop
/// </author>
/// <owner>
/// Philip Koop
/// </owner>
/// <summary>
/// A spot price model with stochastic volatility and convenience yield.
/// </summary>
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Trolle Schwartz Ln(S(t)) process risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Trolle Schwartz Process LnS")]
    public class TrolleSchwartzProcessLnS : RiskFactor
    { 
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Trolle Schwartz X(t) process risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Trolle Schwartz Process X")]
    public class TrolleSchwartzProcessX : RiskFactor
    { 
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Trolle Schwartz Phi(t) process risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Trolle Schwartz Process Phi")]
    public class TrolleSchwartzProcessPhi : RiskFactor
    { 
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Commodity Spot Stochastic Volatility Model, based on Trolle and Schwartz [2007]
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Trolle Schwartz Stochastic Volatility Commodity Spot Model")]
    public class TrolleSchwartzCommoditySpotModel : TrolleSchwartzBase
    {
        private double fInitialVariance = MinVariance;

        #region Parameter for Spot Process

        /// <summary>
        /// Instantaneous volatility for spot process S(t).
        /// </summary>
        public double Spot_Vol
        {
            get
            {
                return fSigma1;
            }

            set
            {
                SetVolatility(ref fSigma1, value);
            }
        }

        #endregion

        #region Parameter for Convenience Yield Process

        /// <summary>
        /// Mean reversion speed for convenience yield process Y(t,T).
        /// </summary>
        public double Yield_Reversion_Speed
        {
            get
            {
                return fGamma;
            }

            set
            {
                SetReversionSpeed(ref fGamma, value);
            }
        }

        /// <summary>
        /// Instantaneous volatility for convenience yield process Y(t,T).
        /// </summary>
        public double Yield_Vol
        {
            get
            {
                return fSigma2;
            }

            set
            {
                SetVolatility(ref fSigma2, value);
            }
        }

        #endregion

        #region Parameter for Variance Process

        /// <summary>
        /// Mean reversion level for the CIR variance process v(t).
        /// </summary>
        public double                 Initial_Variance                
        {
            get
            {
                return fInitialVariance;
            }

            set
            {
                SetVariance(ref fInitialVariance, value, "Initial Variance");
            }
        }

        /// <summary>
        /// Selecting the choice for the discretization scheme of the stochastic volatility CIR process.
        /// </summary>
        public CIRDiscretizationScheme Variance_Discretization_Scheme
        {
            get
            {
                return fCIRDiscretizationScheme;
            }

            set
            {
                fCIRDiscretizationScheme = value;
            }
        }

        /// <summary>
        /// Instantaneous volatility for the CIR variance process v(t).
        /// </summary>
        public double Variance_Vol
        {
            get
            {
                return fSigma3;
            }

            set
            {
                SetVolatility(ref fSigma3, value);
            }
        }

        /// <summary>
        /// Mean reversion level for the CIR variance process v(t).
        /// </summary>
        public double Variance_Reversion_Level
        {
            get
            {
                return fTheta;
            }

            set
            {
                SetVariance(ref fTheta, value, "Variance Reversion Level");
            }
        }

        /// <summary>
        /// Mean reversion speed for the CIR variance process v(t).
        /// </summary>
        public double Variance_Reversion_Speed
        {
            get
            {
                return fKappa;
            }

            set
            {
                SetReversionSpeed(ref fKappa, value);
            }
        }

        #endregion

        #region Risk Factor Correlations

        /// <summary>
        /// Correlation between the driving Wiener processes for the spot and convenience yield processes.
        /// </summary>
        public double Spot_Yield_Correlation
        {
            get
            {
                return fRho12;
            }

            set
            {
                SetCorrelation(ref fRho12, value, "Spot_Yield_Correlation");
            }
        }

        /// <summary>
        /// Correlation between the driving Wiener processes for the spot and variance processes.
        /// </summary>
        public double Spot_Variance_Correlation
        {
            get
            {
                return fRho13;
            }

            set
            {
                SetCorrelation(ref fRho13, value, "Spot_Variance_Correlation");
            }
        }

        /// <summary>
        /// Correlation between the driving Wiener processes for the convenience yield and variance processes.
        /// </summary>
        public double Yield_Variance_Correlation
        {
            get
            {
                return fRho23;
            }

            set
            {
                SetCorrelation(ref fRho23, value, "Yield_Variance_Correlation");
            }
        }

        #endregion

        #region Market Price of Risk

        /// <summary>
        /// Market price of risk for the spot process S(t).
        /// </summary>
        public double Spot_Risk_Premium
        {
            get
            {
                return fLambda1;
            }

            set
            {
                fLambda1 = value;
            }
        }

        /// <summary>
        /// Market price of risk for the convenience yield process Y(t,T).
        /// </summary>
        public double Yield_Risk_Premium
        {
            get
            {
                return fLambda2;
            }

            set
            {
                fLambda2 = value;
            }
        }

        /// <summary>
        /// Market price of risk for the variance process v(t).
        /// </summary>
        public double Variance_Risk_Premium
        {
            get
            {
                return fLambda3;
            }

            set
            {
                fLambda3 = value;
            }
        }

        #endregion

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (TrolleSchwartzCommoditySpotModel)to;

            // Properties
            obj.Initial_Variance = this.Initial_Variance;
            obj.Spot_Vol = this.Spot_Vol;
            obj.Yield_Reversion_Speed = this.Yield_Reversion_Speed;
            obj.Yield_Vol = this.Yield_Vol;
            obj.Variance_Discretization_Scheme = this.Variance_Discretization_Scheme;
            obj.Variance_Vol = this.Variance_Vol;
            obj.Variance_Reversion_Level = this.Variance_Reversion_Level;
            obj.Variance_Reversion_Speed = this.Variance_Reversion_Speed;
            obj.Spot_Yield_Correlation = this.Spot_Yield_Correlation;
            obj.Spot_Variance_Correlation = this.Spot_Variance_Correlation;
            obj.Yield_Variance_Correlation = this.Yield_Variance_Correlation;
            obj.Spot_Risk_Premium = this.Spot_Risk_Premium;
            obj.Yield_Risk_Premium = this.Yield_Risk_Premium;
            obj.Variance_Risk_Premium = this.Variance_Risk_Premium;

            // Fields
        }

        /// <summary>
        /// Sets the initial value of the state variables.
        /// </summary>
        /// <param name="initialLnS">Output of state variable Ln(S).</param>
        /// <param name="initialX">Output of state variable X.</param>
        /// <param name="initialPhi">Output of state variable Phi.</param>
        /// <param name="initialV">Output of state variable v(only set when Using_Full_Truncation is Yes).</param>
        /// <param name="initialVPos">Output of state variable vPos(always set regardless of Using_Full_Truncation).</param>
        /// <param name="initialVNeg">Output of state variable vNeg(only set when Using_Full_Truncation is Yes).</param>
        /// <param name="initialU">Output of state variable U = Sqrt(v)(only set when Using_Full_Truncation is No).</param>
        /// <remarks>
        ///  In order to recover market price at time zero, initial value of X and Phi must be zero.
        /// </remarks>
        protected override void GetInitialStateVariablesValues(Vector initialLnS, Vector initialX, Vector initialPhi, Vector initialV, Vector initialVPos, Vector initialVNeg, Vector initialU)
        {
            initialLnS.Assign(VectorMath.Log(fPriceFactor.GetQuotedSpotPrice()));
            initialX.Assign(0.0);
            initialPhi.Assign(0.0);

            // User-defined attribute Initial_Variance is always positive.
            if (Variance_Discretization_Scheme == CIRDiscretizationScheme.Full_Truncation)
            {
                initialV.Assign(Initial_Variance);
                initialVPos.Assign(initialV);
                initialVNeg.Assign(0.0);
            }
            else if (Variance_Discretization_Scheme == CIRDiscretizationScheme.Zhu)
            {
                initialVPos.Assign(Initial_Variance);
                initialU.Assign(VectorMath.Sqrt(initialVPos));
            }
            else
            {
                throw new AnalyticsException("Unrecognized CIR Discretization Scheme.");
            }
        }
    }

    /// <summary>
    /// Commodity Spot Stochastic Volatility Model, based on Trolle and Schwartz [2007]
    /// </summary>
    [Serializable]
    public abstract class TrolleSchwartzBase : AssetPriceModel, ICashAndCarryForwardFactorModel
    {
        // Static model/system constants
        public const string                CorrelatedNormalFactorLnSID      = "TrolleSchwartzFactorLnS";

        public const string                CorrelatedNormalFactorXID        = "TrolleSchwartzFactorX";
        
        public const string                CorrelatedNormalFactorVarianceID = "TrolleSchwartzFactorVariance";

        public const string                LocalDeterministicFactorPhiID    = "TrolleSchwartzFactorPhi";

        protected const int                NumProcesses                     = 3;    // The 3 processes are the factors driving the spot price, convenience yield, and variance.

        protected const double             MinVariance                      = 1e-8; // CalcUtils.MinVolatility * CalcUtils.MinVolatility

        [NonSerialized]
        protected TrolleSchwartzProcessLnS fLnS                             = null; // State variable log(S), or lower case s.

        [NonSerialized]
        protected TrolleSchwartzProcessX   fX                               = null; // State variable x.

        [NonSerialized]
        protected TrolleSchwartzProcessPhi fPhi                             = null; // State variable phi.

        [NonSerialized]
        protected CorrelatedNormal         fCorrelatedNormalLnS             = null; // Correlated Normal factor driving spot process.

        [NonSerialized]
        protected CorrelatedNormal         fCorrelatedNormalX               = null; // Correlated Normal factor driving convenience yield process.

        [NonSerialized]
        protected CorrelatedNormal         fCorrelatedNormalV               = null; // Correlated Normal factor driving variance process.

        #region Property support

        // Parameter for spot process
        protected double                       fSigma1                  = 0.0;

        // Parameter for convenience yield process
        protected double                       fGamma                   = CalcUtils.MinReversionRate;
        protected double                       fSigma2                  = 0.0;

        // Parameter for variance process
        protected CIRDiscretizationScheme      fCIRDiscretizationScheme = CIRDiscretizationScheme.Zhu;
        protected double                       fSigma3                 = 0.0;
        protected double                       fTheta                 = MinVariance;
        protected double                       fKappa                 = CalcUtils.MinReversionRate;

        // Parameter for risk factor correlations
        protected double                       fRho12                   = 0.0;
        protected double                       fRho23                   = 0.0;
        protected double                       fRho13                   = 0.0;

        // Market price of risk
        protected double                       fLambda1                 = 0.0;
        protected double                       fLambda2                 = 0.0;
        protected double                       fLambda3                 = 0.0;

        #endregion

        #region Model Constants

        // Constants stored for efficiency
        private double fSigma1Sqr;                        // = Sigma_1 * Sigma_1
        private double fOverGamma;                        // = 1 / Gamma
        private double fOver2Gamma;                       // = 1 / (2 * Gamma)
        private double fSigma2OverGamma;                  // = Sigma_2 / Gamma
        private double fEffectiveKappa;                   // = Kappa - Lambda_3 * Sigma_3; this is the effective drift of the variance process v(t) under real world measure.
        private double fOverEffectiveKappa;               // = 1 / fEffectiveKappa
        private double fSigma3Sqr;                        // = Sigma_3 * Sigma_3
        private double fThetaSigma3SqrOver2;              // = (Theta * Sigma_3 * Sigma_3) / 2
        private double fSigma3SqrOver4;                   // = Sigma_3 * Sigma_3 / 4
        private double fGammaPlusHalfEffectiveKappa;      // = Gamma + (Kappa - Lambda_3 * Sigma_3) / 2
        private double fGammaPlusEffectiveKappa;          // = Gamma + (Kappa - Lambda_3 * Sigma_3) 
        private double fOverTwoGammaPlusEffectiveKappa;   // = 1 / [2 * Gamma + (Kappa - Lambda_3 * Sigma_3)]
        private double fLambda1Sigma1MinusSigma1SqrOver2; // = Lambda_1 * Sigma_1 - 0.5 * Sigma_1 * Sigma_1
        private double fConvenienceYieldScaleFactor;      // = Sigma_2 / Gamma + Rho_1_2 * Sigma_1 - Lambda_2
        private double fSigma3Sigma1;                     // = Sigma_3 * Sigma_1

        #endregion

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (TrolleSchwartzBase)to;

            // Properties

            // Fields
            obj.fSigma1 = this.fSigma1;
            obj.fGamma = this.fGamma;
            obj.fSigma2 = this.fSigma2;
            obj.fCIRDiscretizationScheme = this.fCIRDiscretizationScheme;
            obj.fSigma3 = this.fSigma3;
            obj.fTheta = this.fTheta;
            obj.fKappa = this.fKappa;
            obj.fRho12 = this.fRho12;
            obj.fRho23 = this.fRho23;
            obj.fRho13 = this.fRho13;
            obj.fLambda1 = this.fLambda1;
            obj.fLambda2 = this.fLambda2;
            obj.fLambda3 = this.fLambda3;
            obj.fSigma1Sqr = this.fSigma1Sqr;
            obj.fOverGamma = this.fOverGamma;
            obj.fOver2Gamma = this.fOver2Gamma;
            obj.fSigma2OverGamma = this.fSigma2OverGamma;
            obj.fEffectiveKappa = this.fEffectiveKappa;
            obj.fOverEffectiveKappa = this.fOverEffectiveKappa;
            obj.fSigma3Sqr = this.fSigma3Sqr;
            obj.fThetaSigma3SqrOver2 = this.fThetaSigma3SqrOver2;
            obj.fSigma3SqrOver4 = this.fSigma3SqrOver4;
            obj.fGammaPlusHalfEffectiveKappa = this.fGammaPlusHalfEffectiveKappa;
            obj.fGammaPlusEffectiveKappa = this.fGammaPlusEffectiveKappa;
            obj.fOverTwoGammaPlusEffectiveKappa = this.fOverTwoGammaPlusEffectiveKappa;
            obj.fLambda1Sigma1MinusSigma1SqrOver2 = this.fLambda1Sigma1MinusSigma1SqrOver2;
            obj.fConvenienceYieldScaleFactor = this.fConvenienceYieldScaleFactor;
            obj.fSigma3Sigma1 = this.fSigma3Sigma1;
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

            // Check the appropriateness of the variance process
            fEffectiveKappa = fKappa - fLambda3 * fSigma3; // These constants are usually calculated in Prepare(...), but we need to use this constant here, before Prepare(...) is called. 
            if (2.0 * fTheta <= fSigma3 * fSigma3)
            {
                // The Feller condition can be violated when using Zhu's method,
                // although in that case the variance process is no longer chi-squared distributed.
                errors.Add(ErrorLevel.Warning, "The Feller condition for " + GetType().Name + "." + fID.ToCode() + " should be met : 2 * Theta > Sigma_3 * Sigma_3.");
            }
            else if (fEffectiveKappa < CalcUtils.MinReversionRate)
            {
                errors.Add(ErrorLevel.Warning, string.Format("Effective mean reversion speed (Kappa - Lambda_3 * Sigma_3), {0}, for {1} is non-positive.", fEffectiveKappa, GetKey()));
            }

            // Check the appropriateness of the correlation matrix
            SymmetricMatrix corrMatrix;
            if (!ValidateAndCoerceCorrelationMatrix(out corrMatrix))
                errors.Add(ErrorLevel.Warning, "The correlation matrix Rho is not positive definite; it will be coerced.");
        }

        /// <summary>
        /// Attach risk factor processes to the price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            string lnSProcessID = CorrelatedNormalFactorLnSID + FactorID.CodeSeparator + fID;
            string xProcessID   = CorrelatedNormalFactorXID + FactorID.CodeSeparator + fID;
            string vProcessID   = CorrelatedNormalFactorVarianceID + FactorID.CodeSeparator + fID;
            string phiProcessID = LocalDeterministicFactorPhiID + FactorID.CodeSeparator + fID;

            fLnS = riskFactors.RegisterFactor<TrolleSchwartzProcessLnS>(lnSProcessID);
            fCorrelatedNormalLnS = riskFactors.RegisterCorrelatedNormal(lnSProcessID);

            fX = riskFactors.RegisterFactor<TrolleSchwartzProcessX>(xProcessID);
            fCorrelatedNormalX   = riskFactors.RegisterCorrelatedNormal(xProcessID);

            fCorrelatedNormalV   = riskFactors.RegisterCorrelatedNormal(vProcessID);

            fPhi = riskFactors.RegisterFactor<TrolleSchwartzProcessPhi>(phiProcessID);
        }

        /// <inheritdoc />
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            base.GeneratePaths(generator);
            CalculateCommonModelConstants();

            if (fLnS.AlreadyHasPath() && fX.AlreadyHasPath() && fPhi.AlreadyHasPath())
                return;

            PriceFactorList priceFactors = generator.PriceFactors;

            TimeGridIterator scenarioGrid    = generator.TimeIterator();
            VectorCurve      normalValuesLnS = fCorrelatedNormalLnS.Normals;
            VectorCurve      normalValuesX   = fCorrelatedNormalX.Normals;
            VectorCurve      normalValuesV   = fCorrelatedNormalV.Normals;

            VectorCurve      processLnS      = generator.InitialiseRiskFactorPath(fLnS);
            VectorCurve      processX        = generator.InitialiseRiskFactorPath(fX);
            VectorCurve      processPhi      = generator.InitialiseRiskFactorPath(fPhi);

            // By default the risk factor process has initial values of zero. In Step (1) below we will override the initial values.
            processLnS.Clear();
            processX.Clear();
            processPhi.Clear();

            using (var cache = Vector.Cache(priceFactors.NumScenarios))
            {
                // These vectors are used to generate correlated and scaled normal random numbers (the wXi variables) from
                // standard normal draws (the z variables) which in turn are generated from Wiener increments (the w variables.)
                // z1, z2, z3 are the random variables for initial distribution
                Vector z1               = cache.Get();                                           // Standard normal draw for initial distribution of LnS.
                Vector wXi1             = cache.GetClear();                                      // Realized volatility for LnS between time steps i and i - 1. 
                Vector z2               = cache.Get();                                           // Standard normal draw for initial distribution of x.
                Vector wXi2             = cache.GetClear();                                      // Realized volatility for x between time steps i and i - 1. 
                Vector z3               = cache.Get();                                           // Standard normal draw for initial distribution of v.
                Vector wXi3             = cache.GetClear();                                      // Realized volatility for u(t) = sqrt(v(t)) between time steps i and i - 1. 
            
                // State variable Xi[1] = lnS
                Vector lnS              = cache.Get();                                           // Value of LnS process at current  time step i.
                Vector lnSPrev          = cache.Get();                                           // Value of LnS process at previous time step i - 1.
                Vector convenienceYield = cache.GetClear();                                      // initial value of convenience yield at a given term t.

                // State variable Xi[2] = X
                Vector x                = cache.Get();                                           // Value of x process at current  time step i.
                Vector xPrev            = cache.Get();                                           // Value of x process at previous time step i - 1.

                // State variable Xi[3] = phi; this variable is locally deterministic
                Vector phi              = cache.Get();                                           // Value of phi process at current  time step i.
                Vector phiPrev          = cache.Get();                                           // Value of phi process at previous time step i - 1.

                // State variable Xi[4] = v
                // Under Zhu's method:    vPos, u, uPrev, and volatilityTheta must be iteratively updated.
                // Under Full Truncation: vPos, v, vNeg must be iteratively updated.
                Vector vPos             = cache.Get();                                                                              // The current value of variance process "v"; this is always positive at all times, for both Zhu's and Full Truncation Method.
                Vector u                = fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu             ? cache.Get() : null; // Value of u (i.e., the volatility) process at current time step i; used for Zhu's method only.
                Vector uPrev            = fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu             ? cache.Get() : null; // Value of u (i.e., the volatility) process at previous time step i - 1; used for Zhu's method only.
                Vector volatilityTheta  = fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu             ? cache.Get() : null; // Value of time-dependent mean reversion level of volatility process; used for Zhu's method only.
                Vector v                = fCIRDiscretizationScheme == CIRDiscretizationScheme.Full_Truncation ? cache.Get() : null; // A temporary variable that holds the current value of variance process, that can be either positive or negative; used for Full Truncation only.          
                Vector vNeg             = fCIRDiscretizationScheme == CIRDiscretizationScheme.Full_Truncation ? cache.Get() : null; // The negative part of current value of variance process "v" (i.e., zero unless "v" is negative); used for Full truncation method only.

                // Step (1): Realize initial values of state variables Xi.
                GetInitialStateVariablesValues(lnS, x, phi, v, vPos, vNeg, u);

                processLnS.AppendVector(0.0, lnS);
                processX.AppendVector(0.0, x);
                processPhi.AppendVector(0.0, phi);

                int    index    = 0;   // index keeps track of time grid index.
                double prevTime = 0.0; // Records the previous time step (i.e., time corresponding to (index - 1).
                scenarioGrid.Next();   // The first scenario grid value is assumed to be zero; zero vector already appended there, so we skip it.

                // Step (2): Iteratively integrate 4 state variables from step (i-1) to i
                SymmetricMatrix corrMatrix;
                ValidateAndCoerceCorrelationMatrix(out corrMatrix); // Prepare the "proper" correlation matrix "fCorrMatrix", in case input correlations are not positive definite.

                while (scenarioGrid.Next())
                {
                    // Note that this model cannot support stratified sampling in earnest.
                    // However, in case stratification is indeed requested, one-step simulation from time zero to each horizon
                    // is performed, and in such case the stochasticity of the volatility process is lost.
                    // However, for extremely short term simulations (e.g., 1d, 2d market simulation), perhaps
                    // this approach still has some marginal value.
                    if (!generator.IsPathDependant)
                        GetInitialStateVariablesValues(lnS, x, phi, v, vPos, vNeg, u); // Resets everything to time zero values.
                    else
                        index++; // index == 0 is for initial condition and t == 0. So index starts with 1.

                    // Updating state variable X[1] = LnS
                    lnSPrev.DestructiveAssign(lnS);

                    // Updating state variable X[2] = X
                    xPrev.DestructiveAssign(x);

                    // Updating state variable X[3] = Phi
                    phiPrev.DestructiveAssign(phi);

                    // Updating state variable X[4] = v
                    // Under Zhu's method:           vPos is already updated at the end of the loop, and volatilityTheta is calculated at the end of loop every time it's needed.
                    // Under Full Truncation method: vPos, vNeg are already updated at the end of the loop, and v is calculated at the end of loop every time it's needed.
                    if (fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu)
                        uPrev.DestructiveAssign(u);

                    bool   isGammaZero     = Math.Abs(fGamma) < CalcUtils.MinReversionRate;
                    double dt              = generator.IsPathDependant ? scenarioGrid.Delta : scenarioGrid.T;
                    double eMinusGammaDt   = Math.Exp(-fGamma * dt);
                    double gammaTimeScale1 = !isGammaZero ? (1.0 - eMinusGammaDt) * fOverGamma                  : dt;
                    double gammaTimeScale2 = !isGammaZero ? (1.0 - eMinusGammaDt * eMinusGammaDt) * fOver2Gamma : dt;

                    // Calculate the independent standard normal z variables
                    z1.Assign(normalValuesLnS.Y[index]);
                    z2.Assign(normalValuesX.Y[index]);
                    z3.Assign(normalValuesV.Y[index]);

                    // Generate the scaled and correlated Xi variables from the z variables
                    // The wXi's are correlated normals with zero mean and covariance matrix equal to the covariances of the increments of stochastic state variables.
                    // Under Zhu's method:           wXi3 is the realized volatility for volatility process u.
                    // Under Full Truncation method: wXi3 is the realized volatility for variance process v.
                    CalculuateRealizedStateVariableVolatilities(dt, corrMatrix, vPos, uPrev, z1, z2, z3, wXi1, wXi2, wXi3);

                    // Update LnS (aka Xi[1])
                    GetInitialConvenienceYield(convenienceYield, prevTime, scenarioGrid.T);
                    lnS.Assign(lnSPrev + (convenienceYield + fSigma2 * (xPrev + phiPrev) + fLambda1Sigma1MinusSigma1SqrOver2 * vPos) * dt + wXi1);
                    processLnS.AppendVector(scenarioGrid.T, lnS);

                    // Update X (aka Xi[2])
                    x.Assign(eMinusGammaDt * xPrev - gammaTimeScale1 * fConvenienceYieldScaleFactor * vPos + wXi2);
                    processX.AppendVector(scenarioGrid.T, x);

                    // Update phi (aka Xi[3])
                    phi.Assign(eMinusGammaDt * eMinusGammaDt * phiPrev + fSigma2OverGamma * gammaTimeScale2 * vPos);
                    processPhi.AppendVector(scenarioGrid.T, phi);

                    // Update v (aka Xi[4])
                    // Note that regardless of value of Use_Full_Truncation, the process is stored in
                    // fV, and "current value" in vPos.
                    // All other variables (v, vNeg, u, volatilityTheta) are all variables internal to building fV and vPos.
                    // Hence, these "internal variables" shouldn't be used anywhere other than here.
                    if (fCIRDiscretizationScheme == CIRDiscretizationScheme.Full_Truncation)
                    {
                        double eMinusKappaDt  = Math.Exp(-fEffectiveKappa * dt);
                        double kappaTimeScale = Math.Abs(fEffectiveKappa) >= CalcUtils.MinReversionRate ? (1.0 - eMinusKappaDt) / fEffectiveKappa : dt;

                        v.Assign(fTheta * kappaTimeScale + vPos * eMinusKappaDt + vNeg + wXi3);
                        vNeg.AssignMin(v, 0.0);
                        vPos.AssignMax(v, 0.0);
                    }
                    else if (fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu)
                    {
                        double eMinusKappaDtHalf = Math.Exp(-0.5 * fEffectiveKappa * dt);
                        double kappaTimeScale2   = Math.Abs(fEffectiveKappa) >= CalcUtils.MinReversionRate ? (1.0 - eMinusKappaDtHalf) / fEffectiveKappa : 0.5 * dt;

                        CalculateVolatilityProcessTheta(volatilityTheta, vPos, uPrev, fEffectiveKappa, fTheta, fSigma3, dt);
                        u.Assign(volatilityTheta * kappaTimeScale2 + uPrev * eMinusKappaDtHalf + wXi3);
                        vPos.Assign(VectorMath.Sqr(u));
                    }
                    else
                    {
                        throw new AnalyticsException("Unrecognized CIR Discretization Scheme.");
                    }

                    prevTime = scenarioGrid.T;
                }
            }
        }

        /// <summary>
        /// Returns the vector of asset prices at time t
        /// </summary>
        public override void GetValue(Vector vout, double t)
        {
            if (t > 0.0)
            {
                vout.Assign(VectorMath.Exp(fLnS.Path()[t]));
            }
            else
            {
                vout.Assign(fPriceFactor.GetQuotedSpotPrice());
            }
        }

        /// <summary>
        /// Returns vector of ForwardPrice(t, u) / SpotPrice(t) in the forwardFactor argument.
        /// </summary>
        /// <remarks>
        /// Note that the model may not necessarily use the FX rate.
        /// </remarks>
        public virtual void ForwardFactor(Vector forwardFactor, double t, double u, IFxRate fxRate)
        {
            if (t > u)
                t = u; // if historical prices are requested, simulate only up to the date they were fixed

            using (var cache = Vector.CacheLike(forwardFactor))
            {
                Vector initialForwardFactorT = cache.Get();
                GetInitialForwardFactor(initialForwardFactorT, t); // = ForwardFactor(0, t);
                GetInitialForwardFactor(forwardFactor, u);         // = ForwardFactor(0, u);

                forwardFactor.AssignConditional(VectorMath.Abs(initialForwardFactorT) > CalcUtils.MinAssetPrice, forwardFactor / initialForwardFactorT, 0.0);

                if (t >= CalcUtils.MinTime)
                {
                    bool   isGammaZero    = Math.Abs(fGamma) < CalcUtils.MinReversionRate;
                    double dt             = u - t;
                    double eMinusGammaDt  = Math.Exp(-fGamma * dt);
                    double h2             = !isGammaZero ? fSigma2 * (1.0 - eMinusGammaDt) / fGamma : fSigma2 * dt;
                    double h3             = !isGammaZero ? 0.5 * fSigma2 * (1.0 - eMinusGammaDt * eMinusGammaDt) / fGamma : fSigma2 * dt;

                    // The forward price is calculated directly from the model parameters
                    forwardFactor.MultiplyBy(VectorMath.Exp(h2 * fX.Path()[t] + h3 * fPhi.Path()[t]));
                }
                else if (t < 0.0)
                {
                    Debug.Assert(false, "ForwardFactor invoked unexpectedly");
                    forwardFactor.Assign(1.0);
                }
            }
        }

        #region Correlation and Covariance Matrices Handling

        /// <summary>
        /// Returns true iff the correlation matrix for the Wiener processes is positive definite, and stores 
        /// </summary>
        protected bool ValidateAndCoerceCorrelationMatrix(out SymmetricMatrix corrMatrix)
        {
            var correlation      = SymmetricMatrix.Create(NumProcesses);
            Matrix decomposition = Matrix.Create(NumProcesses, NumProcesses);

            correlation[0, 0]       = 1.0;
            correlation[1, 1]       = 1.0;
            correlation[2, 2]       = 1.0;

            correlation[1, 0]       = fRho12;
            correlation[2, 0]       = fRho13;
            correlation[1, 2]       = fRho23;
            
            if (correlation.TryCalculateCholeskyDecomposition(decomposition))
            {
                corrMatrix = correlation;
                return true;
            }

            var decomp = correlation.EigenDecomposition(true);
            corrMatrix = SymmetricMatrix.RecombineEigenDecomposition(decomp.Decomposition);
            return false;
        }

        /// <summary>
        /// Computes the realized volatilities for state variables s(t), x(t), u(t) = sqrt(v(t)) from time t to time (t + dt).
        /// </summary>
        /// <param name="dt">Simulation time increment.</param>
        /// <param name="v">Value of variance process v(t).</param>
        /// <param name="u">Value of volatility process u(t).</param>
        /// <param name="z1">A vector of independent standard normal variables.</param>
        /// <param name="z2">A vector of independent standard normal variables.</param>
        /// <param name="z3">A vector of independent standard normal variables.</param>
        /// <param name="wXi1">Realized volatility for s(t).</param>
        /// <param name="wXi2">Realized volatility for x(t).</param>
        /// <param name="wXi3">Realized volatility for u(t) = sqrt(v(t)).</param>
        /// <remarks>
        /// By "realized volatility" for a given stochastic process s(t) it means
        /// (realized volatility) = [s(t + dt) - s(t)] - E[s(t + dt) - s(t)] 
        /// </remarks>
        protected void CalculuateRealizedStateVariableVolatilities(double dt, SymmetricMatrix corrMatrix, Vector v, Vector u, Vector z1, Vector z2, Vector z3, Vector wXi1, Vector wXi2, Vector wXi3)
        {
            using (var cache = Vector.CacheLike(v))
            {
                // Calculating the covariance matrix
                bool   isGammaZero = Math.Abs(fGamma) < CalcUtils.MinReversionRate;
                bool   isKappaZero = Math.Abs(fEffectiveKappa) < CalcUtils.MinReversionRate;
                double xTimeScale1 = !isGammaZero ? fOverGamma * (1.0 - Math.Exp(-fGamma * dt))        : dt;
                double xTimeScale2 = !isGammaZero ? fOver2Gamma * (1.0 - Math.Exp(-2.0 * fGamma * dt)) : dt;
                Vector covMatrix00 = cache.Get();
                Vector covMatrix11 = cache.Get();
                Vector covMatrix22 = cache.Get();
                Vector covMatrix01 = cache.Get();
                Vector covMatrix02 = cache.Get();
                Vector covMatrix12 = cache.Get();
                Vector c00         = cache.Get();
                Vector c11         = cache.Get();
                Vector c22         = cache.Get();
                Vector c10         = cache.Get();
                Vector c20         = cache.Get();
                Vector c21         = cache.Get();

                covMatrix00.Assign(fSigma1Sqr * dt * v);
                covMatrix11.Assign(xTimeScale2 * v);
                covMatrix01.Assign(corrMatrix[0, 1] * fSigma1 * xTimeScale1 * v);

                if (fCIRDiscretizationScheme == CIRDiscretizationScheme.Full_Truncation)
                {
                    bool   isGammaPlusKappaZero = Math.Abs(fGammaPlusEffectiveKappa) < CalcUtils.MinReversionRate;
                    double vTimeScale           = !isKappaZero          ? fOverEffectiveKappa * (1.0 - Math.Exp(-fEffectiveKappa * dt))                                 : dt;
                    double vTimeScale2          = !isKappaZero          ? fOverEffectiveKappa * (Math.Exp(-fEffectiveKappa * dt) - Math.Exp(-2.0 * fEffectiveKappa * dt)) : dt;
                    double vGammaTimeScale      = !isGammaPlusKappaZero ? (1.0 - Math.Exp(-fGammaPlusEffectiveKappa * dt)) / fGammaPlusEffectiveKappa                   : dt;

                    covMatrix22.Assign(fSigma3Sqr * vTimeScale2 * v + fThetaSigma3SqrOver2 * vTimeScale * vTimeScale);
                    covMatrix02.Assign(corrMatrix[0, 2] * fSigma3Sigma1 * vTimeScale * v);
                    covMatrix12.Assign(corrMatrix[1, 2] * fSigma3 * vGammaTimeScale * v);
                }
                else if (fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu)
                {
                    double uTimeScale = !isKappaZero ? fOverEffectiveKappa * (1.0 - Math.Exp(-fEffectiveKappa * dt)) : dt;
                    double uTimeScaleOver2 = !isKappaZero ? fOverEffectiveKappa * (1.0 - Math.Exp(-0.5 * fEffectiveKappa * dt)) : 0.5 * dt;
                    double covTimeScaleOver2 = Math.Abs(fGammaPlusHalfEffectiveKappa) >= CalcUtils.MinReversionRate ? fOverTwoGammaPlusEffectiveKappa * (1.0 - Math.Exp(-fGammaPlusHalfEffectiveKappa * dt)) : 0.5 * dt;

                    covMatrix22.Assign(fSigma3SqrOver4 * uTimeScale);
                    covMatrix02.Assign(corrMatrix[0, 2] * fSigma3Sigma1 * uTimeScaleOver2 * u);
                    covMatrix12.Assign(corrMatrix[1, 2] * fSigma3 * covTimeScaleOver2 * u);
                }
                else
                {
                    throw new AnalyticsException("Unrecognized CIR Discretization Scheme.");
                }

                // Cholesky Decomposition, assuming that the covariance is indeed positive definite.
                // These are the elements of the lower triangular matrice L such that L * L^T = covariance matrix.
                c00.Assign(VectorMath.Sqrt(VectorMath.Max(covMatrix00, 0.0)));
                c10.AssignConditional(c00 > MinVariance, covMatrix01 / c00, 0.0);
                c20.AssignConditional(c00 > MinVariance, covMatrix02 / c00, 0.0);
                c11.Assign(VectorMath.Sqrt(VectorMath.Max(covMatrix11 - c10 * c10, 0.0)));
                c21.AssignConditional(c11 > MinVariance, (covMatrix12 - c20 * c10) / c11, 0.0);
                c22.Assign(VectorMath.Sqrt(VectorMath.Max(covMatrix22 - c20 * c20 - c21 * c21, 0.0)));

                // Calculate correlated realized volatility
                wXi1.Assign(c00 * z1);
                wXi2.Assign(c10 * z1 + c11 * z2);
                wXi3.Assign(c20 * z1 + c21 * z2 + c22 * z3);
            }
        }

        #endregion

        #region Model Intitial Conditions 

        /// <summary>
        /// Sets the initial value of the state variables.
        /// </summary>
        /// <param name="initialLnS">Output of state variable Ln(S).</param>
        /// <param name="initialX">Output of state variable X.</param>
        /// <param name="initialPhi">Output of state variable Phi.</param>
        /// <param name="initialV">Output of state variable v(only set when Using_Full_Truncation is Yes).</param>
        /// <param name="initialVPos">Output of state variable vPos(always set regardless of Using_Full_Truncation).</param>
        /// <param name="initialVNeg">Output of state variable vNeg(only set when Using_Full_Truncation is Yes).</param>
        /// <param name="initialU">Output of state variable U = Sqrt(v)(only set when Using_Full_Truncation is No).</param>
        protected abstract void GetInitialStateVariablesValues(Vector initialLnS, Vector initialX, Vector initialPhi, Vector initialV, Vector initialVPos, Vector initialVNeg, Vector initialU);

        /// <summary>
        /// Calculates the initial forward convenience yield from time t to time u.
        /// </summary>
        /// <param name="convenienceYield">Output convenience yield.</param>
        /// <param name="t">Input time t.</param>
        /// <param name="u">Input time u.</param>
        /// <remarks>
        /// The initial convenience yield y is the forward rate such that 
        /// initial forward factor from time t to u = Exp(y * (u - t)).
        /// </remarks>
        protected void GetInitialConvenienceYield(Vector convenienceYield, double t, double u)
        {
            if (u - t > CalcUtils.MinTime)
            {
                // In conventional setting, the convenience yield is defined such that the overall forward factor is
                // (Forward factor) = Exp((r-c) * t), where r = interest rate, c =  convenience yield rate.
                // However, the convenience yield Y of this model is defined such that
                // (Forward factor) = Exp(Y * t), i.e., Y = r - c, and is the overall effective forward rate. 
                // Hence, the initial forward factor must be Exp(Y * t), and the initial convenience yield must be Y.
                using (var cache = Vector.CacheLike(convenienceYield))
                {
                    Vector forwardFactorT = cache.Get();
                    Vector forwardFactorU = cache.Get();
                    GetInitialForwardFactor(forwardFactorT, t);
                    GetInitialForwardFactor(forwardFactorU, u);
                    convenienceYield.AssignConditional(forwardFactorU >= CalcUtils.SMALL, VectorMath.Log(forwardFactorU / forwardFactorT) / (u - t), 0.0);
                }
            }
            else
            {
                convenienceYield.Assign(0.0);
            }
        }

        /// <summary>
        /// Calculates the initial forward factor from time 0 to time u.
        /// </summary>
        /// <param name="forwardFactor">Output forward factor.</param>
        /// <param name="u">Input time u.</param>
        /// <remarks>
        /// Note that the initial forward factor here is always in domestic currency/rates.
        /// </remarks>
        protected virtual void GetInitialForwardFactor(Vector forwardFactor, double u)
        {
            double t = 0.0;

            if (fPriceFactor is ICashAndCarryPrice)
            {
                ICashAndCarryPrice cashAndCarryPrice = (ICashAndCarryPrice)fPriceFactor;

                // In conventional setting, the convenience yield is defined such that the overall forward factor is
                // (Forward factor) = Exp((r-c) * t), where r = interest rate, c =  convenience yield rate.
                // However, the convenience yield Y of this model is defined such that
                // (Forward factor) = Exp(Y * t), i.e., Y = r - c, and is the overall effective forward rate. 
                // Hence, the initial forward factor must be Exp(Y * t), and the initial convenience yield must be Y.
                cashAndCarryPrice.YieldFactor(forwardFactor, t, u);
                forwardFactor.MultiplyBy(1.0 / cashAndCarryPrice.DomesticRate().Get(t, u));
            }
            else
            {
                forwardFactor.Assign(1.0);
            }
        }

        #endregion

        #region Properties Support Methods

        /// <summary>
        /// Reversion speed property setter that enforces minimum absolute value for non-zero rates.
        /// </summary>
        /// <remarks>
        /// We coerce small absolute values of the reversion rate to zero because in any case we
        /// would not want to divide by them - we would treat them as zero anyway.
        /// </remarks>
        protected void SetReversionSpeed(ref double speed, double value)                                  
        {
            if (Math.Abs(value) >= CalcUtils.MinReversionRate)
                speed = value;
            else
                speed = 0.0;
        }

        /// <summary>
        /// Variance property setter that enforces a minimum value.
        /// </summary>
        /// <remarks>
        /// Variance should be non-zero; used for initial condition or mean reversion level.
        /// </remarks>
        protected void SetVariance(ref double variance, double value, string name)                                     
        {
            if (value >= MinVariance)
                variance = value;
            else
                throw new AnalyticsException(string.Format("{0} for the variance process cannot be less than {1}.", name, MinVariance));
        }

        /// <summary>
        /// Volatility property setter that coerce it to be non-negative.
        /// </summary>
        protected void SetVolatility(ref double volatility, double value)                                 
        {
            volatility = Math.Max(value, 0.0);
        }

        /// <summary>
        /// Correlation property setter that throws an error if it's outside of [-1, 1].
        /// </summary>
        protected void SetCorrelation(ref double correlation, double value, string name)                               
        {
            if (-1.0 <= value && value <= 1.0)
                correlation = value;
            else
                throw new AnalyticsException(string.Format("Correlation {0} must be between -1.0 and 1.0.", name));
        }

        /// <summary>
        /// Volatilities curve property setter that throws an error if the input volatilies are errorenous in some way.
        /// </summary>
        protected void SetVolatilitiesCurve(DoubleCurveFlatLeft inVolatilities, string name, ref DoubleCurveFlatLeft volatilities) 
        {
            if (inVolatilities.Equals(volatilities))
                return;

            string errorMsg = string.Empty;
            if (!ValidateVolatilitiesCurve(inVolatilities, name, ref errorMsg))
                throw new AnalyticsException(errorMsg);

            volatilities.Assign(inVolatilities);
        }

        /// <summary>
        /// Returns true if given volatilities curve is appropriate; otherwise false, with reasons given in errorMsg.
        /// </summary>
        protected bool ValidateVolatilitiesCurve(DoubleCurveFlatLeft volatilities, string name, ref string errorMsg)         
        {
            foreach (double volatility in volatilities.Y)
            {
                if (volatility < 0.0)
                {
                    errorMsg = string.Format("Volatility entries for {0} must be non-negative.", name);
                    return false;
                }
            }

            return true;
        }

        #endregion

        /// <summary>
        /// Calculates the (time-dependent) mean reversion level of the volatility process implied from a CIR variance process. 
        /// </summary>
        /// <param name="vout">The time-dependent mean reversion level (volatilityTheta).</param>
        /// <param name="variance">Current value of variance.</param>
        /// <param name="volatility">Current value of volatility.</param>
        /// <param name="k">Mean reversion speed of the variance process.</param>
        /// <param name="theta">Mean reversion level of the variance process.</param>
        /// <param name="sigma">Volatility of the variance process.</param>
        /// <param name="dt">Time increment step.</param>
        /// <remarks>
        /// Assuming the underlying CIR variance process v(t):
        /// dv(t) = [theta - kappa * v(t)] dt * sigma * sqrt(v(t)) * dW(t)
        /// and the volatility process u(t) is defined as u(t) = sqrt(v(t)).
        /// This u(t) can be written as:
        /// du(t) = 0.5 * [volatilityTheta(dt, u(t)) - k * u(t)] * dt + 0.5 * sigma * dW(t).
        /// This method calculates volatilityTheta(...). 
        /// Details see Zhu et. al. [2008] A Simple and Exact Simulation Approach to Heston Model.
        /// </remarks>
        private static void CalculateVolatilityProcessTheta(Vector vout, Vector variance, Vector volatility, double k, double theta, double sigma, double dt)
        {
            double exp     = Math.Exp(-k * dt);
            double expHalf = Math.Exp(-0.5 * k * dt);
            double adjMean = (theta - 0.25 * sigma * sigma) / k;

            vout.Assign(variance * exp + adjMean * (1 - exp));
            vout.AssignMax(vout, 0.0);
            vout.Assign(k * (VectorMath.Sqrt(vout) - volatility * expHalf) / (1 - expHalf));
        }

        /// <summary>
        /// Update the common constants with appropriate value.
        /// </summary>
        private void CalculateCommonModelConstants()
        {
            fSigma1Sqr                        = fSigma1 * fSigma1;
            fOverGamma                        = Math.Abs(fGamma) >= CalcUtils.MinReversionRate ? 1.0 / fGamma : 0.0;
            fOver2Gamma                       = 0.5 * fOverGamma;
            fSigma2OverGamma                  = fSigma2 * fOverGamma;
            fEffectiveKappa                   = Math.Abs(fKappa - fLambda3 * fSigma3) >= CalcUtils.MinReversionRate ? fKappa - fLambda3 * fSigma3 : 0.0;
            fOverEffectiveKappa               = Math.Abs(fEffectiveKappa) >= CalcUtils.MinReversionRate              ? 1.0 / fEffectiveKappa              : 0.0;
            fSigma3Sqr                        = fSigma3 * fSigma3;
            fThetaSigma3SqrOver2              = 0.5 * fTheta * fSigma3Sqr;
            fSigma3SqrOver4                   = 0.25 * fSigma3Sqr;
            fGammaPlusHalfEffectiveKappa      = fGamma + 0.5 * fEffectiveKappa;
            fGammaPlusEffectiveKappa          = fGamma + fEffectiveKappa;
            fOverTwoGammaPlusEffectiveKappa   = Math.Abs(fGammaPlusHalfEffectiveKappa) >= CalcUtils.MinReversionRate ? 0.5 / fGammaPlusHalfEffectiveKappa : 0.0;
            fLambda1Sigma1MinusSigma1SqrOver2 = fLambda1 * fSigma1 - 0.5 * fSigma1Sqr;
            fConvenienceYieldScaleFactor      = fSigma2 * fOverGamma + fRho12 * fSigma1 - fLambda2;
            fSigma3Sigma1                     = fSigma3 * fSigma1;
        }
    }
}