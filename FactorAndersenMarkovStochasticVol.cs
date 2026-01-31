/// <author>
/// Justin Chan, Philip Koop
/// </author>
/// <owner>
/// Philip Koop
/// </owner>
/// <summary>
/// A futures-based price model with seasonality and stochastic volatility.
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
    /// Andersen Markov Stochastic Vol process Z1(t) risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Andersen Markov Stochastic Volatility Forward Price Process Z1")]
    public class AndersenStochasticVolProcessZ1 : RiskFactor
    {
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Andersen Markov Stochastic Vol process Z2(t) risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Andersen Markov Stochastic Volatility Forward Price Process Z2")]
    public class AndersenStochasticVolProcessZ2 : RiskFactor
    {
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Andersen Markov Stochastic Vol process Y11(t) risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Andersen Markov Stochastic Volatility Forward Price Process Y11")]
    public class AndersenStochasticVolProcessY11 : RiskFactor
    {
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Andersen Markov Stochastic Vol process Y12(t) risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Andersen Markov Stochastic Volatility Forward Price Process Y12")]
    public class AndersenStochasticVolProcessY12 : RiskFactor
    {
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Andersen Markov Stochastic Vol process Y22(t) risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Andersen Markov Stochastic Volatility Forward Price Process Y22")]
    public class AndersenStochasticVolProcessY22 : RiskFactor
    { 
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Andersen Markov Stochastic Vol process Chi1(t) risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Andersen Markov Stochastic Volatility Forward Price Process Chi1")]
    public class AndersenStochasticVolProcessChi1 : RiskFactor
    {
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Andersen Markov Stochastic Vol process Chi2(t) risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Andersen Markov Stochastic Volatility Forward Price Process Chi2")]
    public class AndersenStochasticVolProcessChi2 : RiskFactor
    { 
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Commodity Future Stochastic Volatility Model, based on Andersen's Markovian framework [2008]
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Andersen Markov Stochastic Volatility Forward Price Model")]
    public class AndersenStochasticVolForwardPriceModel : AndersenStochasticVolBase
    {
        private double fInitialV = MinVariance;

        /// <summary>
        /// Initializes a new instance of the AndersenStochasticVolForwardPriceModel class.
        /// </summary>
        public AndersenStochasticVolForwardPriceModel()
        {
            Use_Euler_Discretization = YesNo.Yes;
        }

        #region Parameter for Z1, Z2 Processes

        /// <summary>
        /// Yes for using Euler discretization scheme; no for partial integration.
        /// </summary>
        public YesNo                   Use_Euler_Discretization       
        {
            get
            {
                return fUseEulerDiscretization ? YesNo.Yes : YesNo.No;
            }

            set
            {
                fUseEulerDiscretization = (value == YesNo.Yes) ? true : false;
            }
        }

        /// <summary>
        /// Contributes to the short volatility and controls long-short correlation.
        /// </summary>
        public double Vol_1
        {
            get
            {
                return fEta1;
            }

            set
            {
                fEta1 = value;
            }
        }

        /// <summary>
        /// Contributes to the short volatility
        /// </summary>
        public double Vol_2
        {
            get
            {
                return fEta2;
            }

            set
            {
                fEta2 = value;
            }
        }

        /// <summary>
        /// Controls the long volatility
        /// </summary>
        public double Vol_Long_Term
        {
            get
            {
                return fEtaInfinity;
            }

            set
            {
                fEtaInfinity = value;
            }
        }

        /// <summary>
        /// Mean reversion speed for Z1 process.
        /// </summary>
        public double Reversion_Speed
        {
            get
            {
                return fGamma;
            }

            set
            {
                SetReversionSpeed(ref fGamma, value, "Reversion Speed");
            }
        }

        /// <summary>
        /// Controls the hump shape of the volatility profile
        /// </summary>
        public double Vol_Hump
        {
            get
            {
                return fDelta;
            }

            set
            {
                if (value >= 0)
                    fDelta = value;
                else
                    throw new AnalyticsException(string.Format("Model parameter Vol_Hump cannot be negative."));
            }
        }

        #endregion

        #region Parameter for Variance Process

        /// <summary>
        /// Mean reversion level for the CIR variance process v(t).
        /// </summary>
        public double Initial_Variance               
        {
            get
            {
                return fInitialV;
            }

            set
            {
                SetVariance(ref fInitialV, value, "Initial Variance");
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
                SetReversionSpeed(ref fKappa, value, "Variance Reversion Speed");
            }
        }

        #endregion

        #region Risk Factor Correlations

        /// <summary>
        /// Correlation between state variables Z1 and Z2.
        /// </summary>
        public double Factor1_Factor2_Correlation
        {
            get
            {
                return fRho12;
            }

            set
            {
                SetCorrelation(ref fRho12, value, "Factor1 Factor2 Correlation");
            }
        }

        /// <summary>
        /// Correlation between state variables Z1 and v.
        /// </summary>
        public double Factor1_Variance_Correlation
        {
            get
            {
                return fRho13;
            }

            set
            {
                SetCorrelation(ref fRho13, value, "Factor1 Variance Correlation");
            }
        }

        /// <summary>
        /// Correlation between state variables Z2 and v.
        /// </summary>
        public double Factor2_Variance_Correlation
        {
            get
            {
                return fRho23;
            }

            set
            {
                SetCorrelation(ref fRho23, value, "Factor2 Variance Correlation");
            }
        }

        #endregion

        #region Market Price of Risk

        /// <summary>
        /// Market price of risk for the spot process S(t).
        /// </summary>
        public double Factor1_Risk_Premium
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
        public double Factor2_Risk_Premium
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

            var obj = (AndersenStochasticVolForwardPriceModel)to;
            
            // Properties
            obj.Vol_1 = this.Vol_1;
            obj.Vol_2 = this.Vol_2;
            obj.Vol_Long_Term = this.Vol_Long_Term;
            obj.Reversion_Speed = this.Reversion_Speed;
            obj.Vol_Hump = this.Vol_Hump;
            obj.Variance_Discretization_Scheme = this.Variance_Discretization_Scheme;
            obj.Variance_Vol = this.Variance_Vol;
            obj.Variance_Reversion_Level = this.Variance_Reversion_Level;
            obj.Variance_Reversion_Speed = this.Variance_Reversion_Speed;
            obj.Factor1_Factor2_Correlation = this.Factor1_Factor2_Correlation;
            obj.Factor1_Variance_Correlation = this.Factor1_Variance_Correlation;
            obj.Factor2_Variance_Correlation = this.Factor2_Variance_Correlation;
            obj.Factor1_Risk_Premium = this.Factor1_Risk_Premium;
            obj.Factor2_Risk_Premium = this.Factor2_Risk_Premium;
            obj.Variance_Risk_Premium = this.Variance_Risk_Premium;
            obj.Initial_Variance = this.Initial_Variance;
            obj.Use_Euler_Discretization = this.Use_Euler_Discretization;

            // Fields
        }

        /// <summary>
        /// Sets the initial value of the state variables.
        /// </summary>
        /// <param name="initialZ1">Output of state variable z1.</param>
        /// <param name="initialZ2">Output of state variable z2.</param>
        /// <param name="initialV">Output of state variable v(only set when Using_Full_Truncation is Yes).</param>
        /// <param name="initialVPos">Output of state variable vPos(always set regardless of Using_Full_Truncation).</param>
        /// <param name="initialVNeg">Output of state variable vNeg(only set when Using_Full_Truncation is Yes).</param>
        /// <param name="initialU">Output of state variable U = Sqrt(v)(only set when Using_Full_Truncation is No).</param>
        /// <param name="initialY11">Output of locally deterministic state variable Y11.</param>
        /// <param name="initialY12">Output of locally deterministic state variable Y12.</param>
        /// <param name="initialY22">Output of locally deterministic state variable Y22.</param>
        /// <param name="initialChi1">Output of drift state variable Chi1.</param>
        /// <param name="initialChi2">Output of drift state variable Chi2.</param>
        protected override void GetInitialStateVariablesValues(Vector initialZ1, Vector initialZ2, Vector initialV, Vector initialVPos, Vector initialVNeg, Vector initialU, Vector initialY11, Vector initialY12, Vector initialY22, Vector initialChi1, Vector initialChi2)
        { 
            initialZ1.Assign(0.0);

            initialZ2.Assign(0.0);

            if (Variance_Discretization_Scheme == CIRDiscretizationScheme.Full_Truncation)
            {
                initialV.Assign(Initial_Variance);
                initialVPos.Assign(Initial_Variance);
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

            initialY11.Assign(0.0);
            initialY12.Assign(0.0);
            initialY22.Assign(0.0);
            initialChi1.Assign(0.0);
            initialChi2.Assign(0.0);
        }
    }

    /// <summary>
    /// Commodity Future Stochastic Volatility Model, based on Andersen's Markovian framework [2008]
    /// </summary>
    [Serializable]
    public abstract class AndersenStochasticVolBase : ForwardPriceModel
    {
        // Static model/system constants
        public const string                                        CorrelatedNormalFactorZ1ID       = "AndersenStochasticVolFactorZ1";

        public const string                                        CorrelatedNormalFactorZ2ID       = "AndersenStochasticVolFactorZ2";

        public const string                                        CorrelatedNormalFactorVarianceID = "AndersenStochasticVolVariance";

        public const string                                        LocalDeterministicFactorY11ID    = "AndersenStochasticVolFactorY11";

        public const string                                        LocalDeterministicFactorY12ID    = "AndersenStochasticVolFactorY12";

        public const string                                        LocalDeterministicFactorY22ID    = "AndersenStochasticVolFactorY22";

        public const string                                        LocalDeterministicFactorChi1ID   = "AndersenStochasticVolFactorChi1";

        public const string                                        LocalDeterministicFactorChi2ID   = "AndersenStochasticVolFactorChi2";

        protected const double                                     MinVariance             = 1e-8; // CalcUtils.MinVolatility * CalcUtils.MinVolatility
       
        protected const int                                        NumProcesses            = 3;    // The 3 processes are the factors driving Z1, Z2, and variance.

        /// <summary>
        /// The base class always uses Euler Discretization, but has non-Euler discretization capabilities built in. Derived classes can elect to change this flag to false.
        /// </summary>
        protected bool                                             fUseEulerDiscretization = true; 

        [NonSerialized]
        protected AndersenStochasticVolProcessZ1                   fZ1                              = null; // State variable Z1.

        [NonSerialized]
        protected AndersenStochasticVolProcessZ2                   fZ2                              = null; // State variable Z2.

        [NonSerialized]
        protected AndersenStochasticVolProcessY11                  fY11                             = null; // State variable Y11.

        [NonSerialized]
        protected AndersenStochasticVolProcessY12                  fY12                             = null; // State variable Y12.

        [NonSerialized]
        protected AndersenStochasticVolProcessY22                  fY22                             = null; // State variable Y22.

        [NonSerialized]
        protected AndersenStochasticVolProcessChi1                 fChi1                            = null; // State variable Chi1.

        [NonSerialized]
        protected AndersenStochasticVolProcessChi2                 fChi2                            = null; // State variable Chi2.

        [NonSerialized]
        protected CorrelatedNormal                                 fCorrelatedNormalZ1              = null;

        [NonSerialized]
        protected CorrelatedNormal                                 fCorrelatedNormalZ2              = null;

        [NonSerialized]
        protected CorrelatedNormal                                 fCorrelatedNormalVariance        = null;

        #region Property support

        // Parameter for Z1, Z2 processes
        protected RateCurve                    fAlpha                       = new RateCurve();
        protected double                       fEta1                      = 0.0; 
        protected double                       fEta2                      = 0.0;
        protected double                       fEtaInfinity               = 0.0;
        protected double                       fGamma                   = CalcUtils.MinReversionRate;
        protected double                       fDelta                   = 0.0;

        // Parameter for variance process
        protected CIRDiscretizationScheme      fCIRDiscretizationScheme = CIRDiscretizationScheme.Zhu;
        protected double                       fSigma3                 = 0.0;
        protected double                       fTheta                 = MinVariance;
        protected double                       fKappa                 = CalcUtils.MinReversionRate;

        // Parameter for risk factor correlations
        protected double                       fRho12                 = 0.0;
        protected double                       fRho23                 = 0.0;
        protected double                       fRho13                 = 0.0;

        // Market price of risk
        protected double                       fLambda1                 = 0.0;
        protected double                       fLambda2                 = 0.0;
        protected double                       fLambda3                = 0.0;

        #endregion

        #region Model Constants

        // Constants stored for efficiency
        private double       fEffectiveKappa;                    // = Kappa - Lambda_3 * Sigma_3; this is the effective drift of the variance process under real world measure.
        private double       fOverEffectiveKappa;                // = 1 / fEffectiveKappa
        private double       fSigma3Sqr;                         // = Sigma_3 * Sigma_3
        private double       fThetaSigma3SqrOver2;               // = (Theta * Sigma_3 * Sigma_3) / 2
        private double       fSigma3SqrOver4;                    // = Sigma_3 * Sigma_3 / 4
        private double       fEta1SqrPlusEta2Sqr;                // = Eta_1^2 + Eta_2^2
        private double       fEta1EtaInfinity;                   // = Eta_1 * Eta_Infinity
        private double       fEtaInfinitySqr;                    // = Eat_Infinity ^2
        private double       fLambda1Eta1PlusLambda2Eta2;        // = Lambda1 * Eta_1 + Lambda2 * Eta_2
        private double       fLambda1EtaInfinity;                // = Lambda1 * Eta_Infinity
        private double       f2Gamma;                            // = 2.0 * Gamma
        private double       fGammaPlusHalfEffectiveKappa;       // = Gamma + (Kappa - Lambda_3 * Sigma_3) / 2
        private double       fGammaPlusEffectiveKappa;           // = Gamma + (Kappa - Lambda_3 * Sigma_3)
        private double       fCovarW1W2;                         // = Eta_1^2 + Eta_2^2 + 2 * Rho_1_2 * Eta_1 * Eta_2
        private double       fCovarZ1Z2;                         // = Eta_Infinity * (Eta_1 + Eta_2 * Rho_1_2)
        private double       fCovarZ1V;                          // = Sigma_3 * (Eta_1 * Rho_1_3 + Eta_2 * Rho_2_3)
        private double       fCovarZ2V;                          // = Eta_Infinity * Sigma_3 * Rho_1_3
        private double       fCovarZ1U;                          // = (Sigma_3 / 2) * (Eta_1 * Rho_1_3 + Eta_2 * Rho_2_3)
        private double       fCovarZ2U;                          // = (Sigma_3 / 2) * Eta_Infinity * Rho_1_3

        #endregion

        /// <summary>
        /// Exp(alpha(T)) is a seasonal adjustment function, with T a relative time. Set to a curve
        /// with only a zero entry for no seasonality.
        /// </summary>
        public RateCurve Seasonal_Adjustment
        {
            get
            {
                return fAlpha;
            }

            set
            {
                fAlpha.Assign(value);
            }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (AndersenStochasticVolBase)to;

            // Properties
            obj.Seasonal_Adjustment = this.Seasonal_Adjustment;

            // Fields
            obj.fUseEulerDiscretization = this.fUseEulerDiscretization;
            obj.fEta1 = this.fEta1;
            obj.fEta2 = this.fEta2;
            obj.fEtaInfinity = this.fEtaInfinity;
            obj.fGamma = this.fGamma;
            obj.fDelta = this.fDelta;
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
            obj.fEffectiveKappa = this.fEffectiveKappa;
            obj.fOverEffectiveKappa = this.fOverEffectiveKappa;
            obj.fSigma3Sqr = this.fSigma3Sqr;
            obj.fThetaSigma3SqrOver2 = this.fThetaSigma3SqrOver2;
            obj.fSigma3SqrOver4 = this.fSigma3SqrOver4;
            obj.fEta1SqrPlusEta2Sqr = this.fEta1SqrPlusEta2Sqr;
            obj.fEta1EtaInfinity = this.fEta1EtaInfinity;
            obj.fEtaInfinitySqr = this.fEtaInfinitySqr;
            obj.fLambda1Eta1PlusLambda2Eta2 = this.fLambda1Eta1PlusLambda2Eta2;
            obj.fLambda1EtaInfinity = this.fLambda1EtaInfinity;
            obj.f2Gamma = this.f2Gamma;
            obj.fGammaPlusHalfEffectiveKappa = this.fGammaPlusHalfEffectiveKappa;
            obj.fGammaPlusEffectiveKappa = this.fGammaPlusEffectiveKappa;
            obj.fCovarW1W2 = this.fCovarW1W2;
            obj.fCovarZ1Z2 = this.fCovarZ1Z2;
            obj.fCovarZ1V = this.fCovarZ1V;
            obj.fCovarZ2V = this.fCovarZ2V;
            obj.fCovarZ1U = this.fCovarZ1U;
            obj.fCovarZ2U = this.fCovarZ2U;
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
            if (!ValidateCorrelationMatrix())
                errors.Add(ErrorLevel.Warning, "The correlation matrix Rho is not positive definite; it will be coerced.");
        }

        /// <summary>
        /// Attach risk factor processes to the price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            string z1ID               = CorrelatedNormalFactorZ1ID + FactorID.CodeSeparator + fID;
            string z2ID               = CorrelatedNormalFactorZ2ID + FactorID.CodeSeparator + fID;
            string varianceID         = CorrelatedNormalFactorVarianceID + FactorID.CodeSeparator + fID;
            string y11ID              = LocalDeterministicFactorY11ID + FactorID.CodeSeparator + fID;
            string y12ID              = LocalDeterministicFactorY12ID + FactorID.CodeSeparator + fID;
            string y22ID              = LocalDeterministicFactorY22ID + FactorID.CodeSeparator + fID;
            string chi1ID             = LocalDeterministicFactorChi1ID + FactorID.CodeSeparator + fID;
            string chi2ID             = LocalDeterministicFactorChi2ID + FactorID.CodeSeparator + fID;

            fZ1 = riskFactors.RegisterFactor<AndersenStochasticVolProcessZ1>(z1ID);
            fCorrelatedNormalZ1       = riskFactors.RegisterCorrelatedNormal(z1ID);

            fZ2 = riskFactors.RegisterFactor<AndersenStochasticVolProcessZ2>(z2ID);
            fCorrelatedNormalZ2       = riskFactors.RegisterCorrelatedNormal(z2ID);

            fCorrelatedNormalVariance = riskFactors.RegisterCorrelatedNormal(varianceID);

            fY11 = riskFactors.RegisterFactor<AndersenStochasticVolProcessY11>(y11ID);
            fY12 = riskFactors.RegisterFactor<AndersenStochasticVolProcessY12>(y12ID);
            fY22 = riskFactors.RegisterFactor<AndersenStochasticVolProcessY22>(y22ID);

            fChi1 = riskFactors.RegisterFactor<AndersenStochasticVolProcessChi1>(chi1ID);
            fChi2 = riskFactors.RegisterFactor<AndersenStochasticVolProcessChi2>(chi2ID);
        }

        /// <inheritdoc />
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            base.GeneratePaths(generator);

            CalculateCommonModelConstants();

            PriceFactorList priceFactors = generator.PriceFactors;

            TimeGridIterator scenarioGrid         = generator.TimeIterator();
            VectorCurve      normalValuesZ1       = fCorrelatedNormalZ1.Normals;
            VectorCurve      normalValuesZ2       = fCorrelatedNormalZ2.Normals;
            VectorCurve      normalValuesVariance = fCorrelatedNormalVariance.Normals;

            VectorCurve      processZ1            = generator.InitialiseRiskFactorPath(fZ1);
            VectorCurve      processZ2            = generator.InitialiseRiskFactorPath(fZ2);
            VectorCurve      processY11           = generator.InitialiseRiskFactorPath(fY11);
            VectorCurve      processY12           = generator.InitialiseRiskFactorPath(fY12);
            VectorCurve      processY22           = generator.InitialiseRiskFactorPath(fY22);
            VectorCurve      processChi1          = generator.InitialiseRiskFactorPath(fChi1);
            VectorCurve      processChi2          = generator.InitialiseRiskFactorPath(fChi2);

            // By default the risk factor process has initial values of zero. In Step (1) below we will override the initial values.
            processZ1.Clear();
            processZ2.Clear();
            processY11.Clear();
            processY12.Clear();
            processY22.Clear();
            processChi1.Clear();
            processChi2.Clear();

            using (var cache = Vector.Cache(priceFactors.NumScenarios))
            {
                // These vectors are used to generate correlated and scaled normal random numbers (the wXi variables) from
                // standard normal draws (the z variables) which in turn are generated from Wiener increments (the w variables.)
                Vector draw1           = cache.Get();      // Standard normal draw for initial distribution of Z1.
                Vector wXi1            = cache.Get();      // Realized volatility for Z1 between time steps i and i - 1. 
                Vector draw2           = cache.Get();      // Standard normal draw for initial distribution of Z2.
                Vector wXi2            = cache.Get();      // Realized volatility for Z2 between time steps i and i - 1. 
                Vector draw3           = cache.Get();      // Standard normal draw for initial distribution of v.
                Vector wXi3            = cache.Get();      // Realized volatility for u(t) = sqrt(v(t)) between time steps i and i - 1. 

                // State variable Z1
                Vector z1              = cache.Get();      // Value of Z1 process at current  time step i.
                Vector z1Prev          = cache.Get();      // Value of Z1 process at previous time step i - 1.

                // State variable Z2
                Vector z2              = cache.Get();      // Value of Z2 process at current  time step i.
                Vector z2Prev          = cache.Get();      // Value of Z2 process at previous time step i - 1.

                // State variable v
                // Under Zhu's method:    vPos, u, uPrev, and volatilityTheta must be iteratively updated.
                // Under Full Truncation: vPos, v, vNeg must be iteratively updated.
                Vector vPos             = cache.Get();                                                                              // The current value of variance process "v"; this is always positive at all times, for both Zhu's and Full Truncation Method.
                Vector u                = fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu             ? cache.Get() : null; // Value of u (i.e., the volatility) process at current time step i; used for Zhu's method only.
                Vector uPrev            = fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu             ? cache.Get() : null; // Value of u (i.e., the volatility) process at previous time step i - 1; used for Zhu's method only.
                Vector volatilityTheta  = fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu             ? cache.Get() : null; // Value of time-dependent mean reversion level of volatility process; used for Zhu's method only.
                Vector v                = fCIRDiscretizationScheme == CIRDiscretizationScheme.Full_Truncation ? cache.Get() : null; // A temporary variable that holds the current value of variance process, that can be either positive or negative; used for Full Truncation only.          
                Vector vNeg             = fCIRDiscretizationScheme == CIRDiscretizationScheme.Full_Truncation ? cache.Get() : null; // The negative part of current value of variance process "v" (i.e., zero unless "v" is negative); used for Full truncation method only.

                // State variable Y11; this variable is locally deterministic
                Vector y11              = cache.Get();      // Value of Y11 process at current  time step i.

                // State variable Y12; this variable is locally deterministic
                Vector y12              = cache.Get();      // Value of Y12 process at current  time step i.

                // State variable Y22; this variable is locally deterministic
                Vector y22              = cache.Get();      // Value of Y22 process at current  time step i.

                // State variable Chi1; this variable is locally deterministic and represent the market price of risk drift of W1.
                Vector chi1             = cache.Get();      // Value of Chi1 process at current  time step i.

                // State variable Chi2; this variable is locally deterministic and represent the market price of risk drift of W2.
                Vector chi2             = cache.Get();      // Value of Chi2 process at current  time step i.

                // Step (1): Sample (and realize) initial values of state variables Xi.
                GetInitialStateVariablesValues(z1, z2, v, vPos, vNeg, u, y11, y12, y22, chi1, chi2);

                processZ1.AppendVector(0.0, z1);
                processZ2.AppendVector(0.0, z2);

                // Y11, Y12, Y22, Chi1, Chi2 are deterministic at time zero
                processY11.AppendVector(0.0, y11);
                processY12.AppendVector(0.0, y12);
                processY22.AppendVector(0.0, y22);
                processChi1.AppendVector(0.0, chi1);
                processChi2.AppendVector(0.0, chi2);

                int    index    = 0;   // index keeps track of time grid index.
                double prevTime = 0.0; // Records the previous time step (i.e., time corresponding to (index - 1).
                scenarioGrid.Next();   // The first scenario grid value is assumed to be zero; zero vector already appended there, so we skip it.

                while (scenarioGrid.Next())
                {
                    // Note that this model cannot support stratified sampling in earnest.
                    // However, in case stratification is indeed requested, one-step simulation from time zero to each horizon
                    // is performed, and in such case the stochasticity of the volatility process is lost.
                    // However, for extremely short term simulations (e.g., 1d, 2d market simulation), perhaps
                    // this approach still has some marginal value.
                    if (!generator.IsPathDependant)
                        GetInitialStateVariablesValues(z1, z2, v, vPos, vNeg, u, y11, y12, y22, chi1, chi2); // Resets everything to time zero values.
                    else
                        index++; // index == 0 is for initial condition and t == 0. So index starts with 1.

                    z1Prev.DestructiveAssign(z1);

                    z2Prev.DestructiveAssign(z2);

                    // Under Zhu's method:           vPos is already updated at the end of the loop, and volatilityTheta is calculated at the end of loop every time it's needed.
                    // Under Full Truncation method: vPos, vNeg are already updated at the end of the loop, and v is calculated at the end of loop every time it's needed.
                    if (fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu)
                        uPrev.DestructiveAssign(u);

                    double dt                     = generator.IsPathDependant ? scenarioGrid.Delta : scenarioGrid.T;
                    double onePlusDeltat          = 1.0 + fDelta * prevTime;
                    double expOverOnePlusDelta    = Math.Exp(fGamma * prevTime) / onePlusDeltat;
                    double expOverOnePlusDeltaSqr = expOverOnePlusDelta * expOverOnePlusDelta;

                    // Calculate the independent standard normal z variables
                    draw1.Assign(normalValuesZ1.Y[index]);
                    draw2.Assign(normalValuesZ2.Y[index]);
                    draw3.Assign(normalValuesVariance.Y[index]);

                    // Generates non-Euler discretization correction factors
                    double alpha1;
                    double alpha2;
                    double alpha3;
                    double alpha4;
                    double a1;
                    double a2;
                    CalculateNonEulerDiscretizationCorrectionFactors(scenarioGrid.T, prevTime, out alpha1, out alpha2, out alpha3, out alpha4, out a1, out a2);

                    // Generate the scaled and correlated Xi variables from the z variables
                    // The wXi's are correlated normals with zero mean and covariance matrix equal to the covariances of the increments of stochastic state variables.
                    // Under Zhu's method:           wXi3 is the realized volatility for volatility process u.
                    // Under Full Truncation method: wXi3 is the realized volatility for variance process v.
                    CalculateRealizedStateVariableVolatilities(dt, vPos, uPrev, draw1, draw2, draw3, alpha1, alpha2, alpha3, alpha4, wXi1, wXi2, wXi3);

                    // Update Z1 process
                    if (fUseEulerDiscretization)
                    {
                        z1.Assign((1.0 + (fDelta / onePlusDeltat - fGamma) * dt) * z1Prev + wXi1);
                    }
                    else
                    {
                        double ratioOnePlusDeltat = (1.0 + fDelta * scenarioGrid.T) / onePlusDeltat;
                        double expMinusGammaDt    = Math.Exp(-fGamma * dt);
                        z1.Assign(ratioOnePlusDeltat * expMinusGammaDt * z1Prev + wXi1);
                    }

                    processZ1.AppendVector(scenarioGrid.T, z1);

                    // Update Z2 process
                    z2.Assign(z2Prev + wXi2);
                    processZ2.AppendVector(scenarioGrid.T, z2);

                    // Update Y11 process
                    y11.Add(fEta1SqrPlusEta2Sqr * expOverOnePlusDeltaSqr * vPos * dt * a1); // a1 equals to 1 in Euler discretization scheme.
                    processY11.AppendVector(scenarioGrid.T, y11);

                    // Update Y12 process
                    y12.Add(fEta1EtaInfinity * expOverOnePlusDelta * vPos * dt * a2); // a2 equals to 1 in Euler discretization scheme.
                    processY12.AppendVector(scenarioGrid.T, y12);

                    // Update Y22 process
                    y22.Add(fEtaInfinitySqr * vPos * dt);
                    processY22.AppendVector(scenarioGrid.T, y22);

                    // Update Chi1 process
                    chi1.Add(fLambda1Eta1PlusLambda2Eta2 * expOverOnePlusDelta * vPos * dt * alpha2); // alpha2 equals to 1 in Euler discretization scheme.
                    processChi1.AppendVector(scenarioGrid.T, chi1);

                    // Update Chi1 process
                    chi2.Add(fLambda1EtaInfinity * vPos * dt);
                    processChi2.AppendVector(scenarioGrid.T, chi2);

                    // Update v process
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
        /// Return forward price for delivery on price date from the perspective of time t.
        /// </summary>
        ///  <remark>
        /// Note that priceDate is a date, but t is a year fraction relative to the simulation base date.
        /// </remark>
        protected override void CalculateValue(Vector vout, double t, TDate priceDate)
        {
            vout.Assign(Math.Log(GetInitialForwardPrice(priceDate)));  // = Log(F(0, T)

            double priceTime = CalcUtils.DaysToYears(fPriceFactor.Curve.GetNextPoint(priceDate) - fPriceFactor.fParent.BaseDate);

            if (t > priceTime)
                t = priceTime; // if historical prices are requested, simulate only up to the date they were fixed

            if (t >= 0.0)
            {
                double expAT             = Math.Exp(fAlpha[priceTime]);       // Seasonality factor
                double exp2AT            = expAT * expAT;                // Seasonality factor        
                double expMinusGammaT    = Math.Exp(-fGamma * priceTime);
                double expMinusGammat    = Math.Exp(-fGamma * t);
                double onePlusDeltaT     = 1.0 + fDelta * priceTime;
                double onePlusDeltat     = 1.0 + fDelta * t;
 
                using (var cache = Vector.Cache(fParent.NumScenarios))
                {
                    // Given the initial forward curve F(0, T), the forward price F(t,T) is Markovian with respect to state variables
                    // (Z1, Z2, Y11, Y12, Y22, Chi1, Chi2), which are built in ValidateCache(). Note that F(t,T) doesn't directly depend on the volatility
                    // process v(t).
                    vout.Add(expAT * (onePlusDeltaT / onePlusDeltat) * (expMinusGammaT / expMinusGammat) * fZ1.Path()[t]); //// Log(F(t,T)) = Log(F(0, T)) + Exp(A(T)) * [(1+Delta*T) / (1+Delta*t)] * Exp(-Gamma*(T-t)) * Z1(t)
                    vout.Add(expAT * fZ2.Path()[t]);                                                                       ////               + Exp(A(T)) * Z2(t)
                    vout.Add(-0.5 * exp2AT * Math.Pow(onePlusDeltaT * expMinusGammaT, 2.0) * fY11.Path()[t]);              ////               - 0.5 * Exp(2*A(T)) * (1+Delta*T)^2 * Exp(-2*Gamma*T) * Y11(t)
                    vout.Add(-0.5 * exp2AT * fY22.Path()[t]);                                                              ////               - 0.5 * Exp(2*A(T)) * Y22(t)
                    vout.Add(-exp2AT * onePlusDeltaT * expMinusGammaT * fY12.Path()[t]);                                   ////               - Exp(2*A(T)) * (1+Delta*T) * Exp(-Gamma*t) * Y12(t)
                    vout.Add(expAT * onePlusDeltaT * expMinusGammaT * fChi1.Path()[t]);                                    ////               + Exp(A(T)) * (1+Delta*T) * Exp(-Gamma*t) * Chi1(t)
                    vout.Add(expAT * fChi2.Path()[t]);                                                                     ////               + Exp(A(T)) * Chi2(t)
                }
            }

            vout.AssignExp(vout);
        }

        #region Model Initial Conditions

        /// <summary>
        /// Sets the initial value of the state variables.
        /// </summary>
        /// <param name="initialZ1">Output of state variable z1.</param>
        /// <param name="initialZ2">Output of state variable z2.</param>
        /// <param name="initialV">Output of state variable v(only set when Using_Full_Truncation is Yes).</param>
        /// <param name="initialVPos">Output of state variable vPos(always set regardless of Using_Full_Truncation).</param>
        /// <param name="initialVNeg">Output of state variable vNeg(only set when Using_Full_Truncation is Yes).</param>
        /// <param name="initialU">Output of state variable U = Sqrt(v)(only set when Using_Full_Truncation is No).</param>
        /// <param name="initialY11">Output of locally deterministic state variable Y11.</param>
        /// <param name="initialY12">Output of locally deterministic state variable Y12.</param>
        /// <param name="initialY22">Output of locally deterministic state variable Y22.</param>
        /// <param name="initialChi1">Output of drift state variable Chi1.</param>
        /// <param name="initialChi2">Output of drift state variable Chi2.</param>
        protected abstract void GetInitialStateVariablesValues(Vector initialZ1, Vector initialZ2, Vector initialV, Vector initialVPos, Vector initialVNeg, Vector initialU, Vector initialY11, Vector initialY12, Vector initialY22, Vector initialChi1, Vector initialChi2);

        /// <summary>
        /// Gets the initial forward price at given price date.
        /// </summary>
        /// <param name="priceDate">The given price date.</param>
        /// <returns>
        /// The initial forward price.
        /// </returns>
        protected virtual double GetInitialForwardPrice(double priceDate)
        {
            if (fPriceFactor.Curve.Count < 1)
                return 0.0;
            else
                return fPriceFactor.Curve[priceDate];
        }

        #endregion

        #region Correlation and Covariance Matrices Handling

        /// <summary>
        /// Returns true iff the correlation matrix for the Wiener processes is positive definite, and stores 
        /// </summary>
        protected bool ValidateCorrelationMatrix()
        {
            var correlation   = SymmetricMatrix.Create(NumProcesses);
            var decomposition = Matrix.Create(NumProcesses, NumProcesses);

            correlation[0, 0] = 1.0;
            correlation[1, 1] = 1.0;
            correlation[2, 2] = 1.0;

            correlation[1, 0] = fRho12;
            correlation[2, 0] = fRho13;
            correlation[1, 2] = fRho23;

            return correlation.TryCalculateCholeskyDecomposition(decomposition);
        }

        /// <summary>
        /// Computes the realized volatilities for state variables s(t), x(t), u(t) = sqrt(v(t)) from time t to time (t + dt).
        /// </summary>
        /// <param name="dt">Simulation time increment.</param>
        /// <param name="v">Value of variance process v(t).</param>
        /// <param name="u">Value of volatility process u(t).</param>
        /// <param name="draw1">A vector of independent standard normal variables.</param>
        /// <param name="draw2">A vector of independent standard normal variables.</param>
        /// <param name="draw3">A vector of independent standard normal variables.</param>
        /// <param name="wXi1">Realized volatility for s(t).</param>
        /// <param name="wXi2">Realized volatility for x(t).</param>
        /// <param name="wXi3">Realized volatility for u(t) = sqrt(v(t)).</param>
        /// <param name="alpha1">Non-Euler correction factor alpha1.</param>
        /// <param name="alpha2">Non-Euler correction factor alpha2.</param>
        /// <param name="alpha3">Non-Euler correction factor alpha3.</param>
        /// <param name="alpha4">Non-Euler correction factor alpha4.</param>
        /// <remarks>
        /// By "realized volatility" for a given stochastic process s(t) it means
        /// (realized volatility) = [s(t + dt) - s(t)] - E[s(t + dt) - s(t)] 
        /// </remarks>
        protected void CalculateRealizedStateVariableVolatilities(double dt, Vector v, Vector u, Vector draw1, Vector draw2, Vector draw3, double alpha1, double alpha2, double alpha3, double alpha4, Vector wXi1, Vector wXi2, Vector wXi3)
        {
            using (var cache = Vector.CacheLike(v))
            {
                // Calculating the covariance matrix
                bool   isKappaZero = Math.Abs(fEffectiveKappa) < CalcUtils.MinReversionRate;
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

                // Parameters alpha1, alpha2, alpha3, alpha4 equals to 1 in Euler discretization scheme. 
                covMatrix00.Assign(fCovarW1W2 * v * dt * alpha1);
                covMatrix11.Assign(fEtaInfinitySqr * v * dt);
                covMatrix01.Assign(fCovarZ1Z2 * v * dt * alpha2);

                if (fCIRDiscretizationScheme == CIRDiscretizationScheme.Full_Truncation)
                {
                    double vTimeScale  = !isKappaZero ? fOverEffectiveKappa * (1.0 - Math.Exp(-fEffectiveKappa * dt))                                 : dt;
                    double vTimeScale2 = !isKappaZero ? fOverEffectiveKappa * (Math.Exp(-fEffectiveKappa * dt) - Math.Exp(-2.0 * fEffectiveKappa * dt)) : dt;

                    covMatrix22.Assign(fSigma3Sqr * vTimeScale2 * v + fThetaSigma3SqrOver2 * vTimeScale * vTimeScale);
                    covMatrix02.Assign(fCovarZ1V * v * dt * alpha4);
                    covMatrix12.Assign(fCovarZ2V * v * dt);
                }
                else if (fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu)
                {
                    double uTimeScale = !isKappaZero ? fOverEffectiveKappa * (1.0 - Math.Exp(-fEffectiveKappa * dt)) : dt;

                    covMatrix22.Assign(fSigma3SqrOver4 * uTimeScale);
                    covMatrix02.Assign(fCovarZ1U * u * dt * alpha3);
                    covMatrix12.Assign(fCovarZ2U * u * dt);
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
                wXi1.Assign(c00 * draw1);
                wXi2.Assign(c10 * draw1 + c11 * draw2);
                wXi3.Assign(c20 * draw1 + c21 * draw2 + c22 * draw3);
            }
        }

        /// <summary>
        /// Calculates correction factors for non-Euler discretization scheme, between time steps t_i and t_{i+1}.
        /// </summary>
        /// <param name="t">Current time step t_i.</param>
        /// <param name="s">Previous time step t_{i-1}</param>
        /// <param name="alpha1">Output correction factor alpha1.</param>
        /// <param name="alpha2">Output correction factor alpha2.</param>
        /// <param name="alpha3">Output correction factor alpha3.</param>
        /// <param name="alpha4">Output correction factor alpha4.</param>
        /// <param name="a1">Output correction factor a1.</param>
        /// <param name="a2">Output correction factor a2.</param>
        /// <param name="a3">Output correction factor a3.</param>
        /// <param name="a4">Output correction factor a4.</param>
        protected virtual void CalculateNonEulerDiscretizationCorrectionFactors(double t, double s, out double alpha1, out double alpha2, out double alpha3, out double alpha4, out double a1, out double a2)
        {
            double a3, a4;

            if (fUseEulerDiscretization)
            {
                alpha1 = 1.0;
                alpha2 = 1.0;
                alpha3 = 1.0;
                alpha4 = 1.0;
                a1     = 1.0;
                a2     = 1.0;
                a3     = 1.0;
                a4     = 1.0;

                return;
            }

            double dt                  = t - s;
            a1                         = GetExpIntegralA(s, dt, true, f2Gamma);
            a2                         = GetExpIntegralA(s, dt, false, fGamma);
            a3                         = GetExpIntegralA(s, dt, false, fGammaPlusHalfEffectiveKappa);
            a4                         = GetExpIntegralA(s, dt, false, fGammaPlusEffectiveKappa);

            double deltaRatio          = (1.0 + fDelta * t) / (1.0 + fDelta * s);
            double expMinusGammaDt     = Math.Exp(-fGamma * dt);
            double expMinusKappaDt     = Math.Exp(-fEffectiveKappa * dt);
            double expMinusHalfKappaDt = Math.Exp(-0.5 * fEffectiveKappa * dt);
            alpha1                     = deltaRatio * deltaRatio * expMinusGammaDt * expMinusGammaDt * a1;
            alpha2                     = deltaRatio * expMinusGammaDt * a2;
            alpha3                     = fCIRDiscretizationScheme == CIRDiscretizationScheme.Zhu             ? a3 * deltaRatio * expMinusGammaDt * expMinusHalfKappaDt : 1.0; // This factor is only used to adjust covariance between Z1 and u processes in Zhu's method.
            alpha4                     = fCIRDiscretizationScheme == CIRDiscretizationScheme.Full_Truncation ? a4 * deltaRatio * expMinusGammaDt * expMinusKappaDt     : 1.0; // This factor is only used to adjust covariance between Z1 and v processes in Full truncation method.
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
        protected void SetReversionSpeed(ref double speed, double value, string name)                                  
        {
            if (Math.Abs(value) >= CalcUtils.MinReversionRate)
                speed = value;
            else
                throw new AnalyticsException(string.Format("Mean reversion rate {0} must be at least of magnitude {1}.", name, CalcUtils.MinReversionRate));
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

            volatilities = inVolatilities;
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
        /// dv(t) = [theta - k * v(t)] dt * sigma * sqrt(v(t)) * dW(t)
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

            vout.Assign(variance * exp + adjMean * (1.0 - exp));
            vout.AssignMax(vout, 0.0);
            vout.Assign(k * (VectorMath.Sqrt(vout) - volatility * expHalf) / (1.0 - expHalf));
        }

        /// <summary>
        /// Update the common constants with appropriate value.
        /// </summary>
        private void CalculateCommonModelConstants()
        {
            fEffectiveKappa              = Math.Abs(fKappa - fLambda3 * fSigma3) >= CalcUtils.MinReversionRate ? fKappa - fLambda3 * fSigma3 : 0.0;
            fOverEffectiveKappa          = Math.Abs(fEffectiveKappa) >= CalcUtils.MinReversionRate             ? 1.0 / fEffectiveKappa        : 0.0;
            fSigma3Sqr                   = fSigma3 * fSigma3;
            fThetaSigma3SqrOver2         = 0.5 * fTheta * fSigma3Sqr;
            fSigma3SqrOver4              = 0.25 * fSigma3Sqr;
            fEta1SqrPlusEta2Sqr          = fEta1 * fEta1 + fEta2 * fEta2;
            fEta1EtaInfinity             = fEta1 * fEtaInfinity;
            fEtaInfinitySqr              = fEtaInfinity * fEtaInfinity;
            fLambda1Eta1PlusLambda2Eta2  = fLambda1 * fEta1 + fLambda2 * fEta2;
            fLambda1EtaInfinity          = fLambda1 * fEtaInfinity;
            f2Gamma                      = 2.0 * fGamma;
            fGammaPlusHalfEffectiveKappa = fGamma + 0.5 * fEffectiveKappa;
            fGammaPlusEffectiveKappa     = fGamma + fEffectiveKappa;
            fCovarW1W2                   = fEta1SqrPlusEta2Sqr + 2.0 * fRho12 * fEta1 * fEta2;
            fCovarZ1Z2                   = fEtaInfinity * (fEta1 + fEta2 * fRho12); 
            fCovarZ1V                    = fSigma3 * (fEta1 * fRho13 + fEta2 * fRho23); 
            fCovarZ2V                    = fEtaInfinity * fSigma3 * fRho13; 
            fCovarZ1U                    = 0.5 * fCovarZ1V;
            fCovarZ2U                    = 0.5 * fCovarZ2V;        
        }

        /// <summary>
        /// Calculates the approximated solution of the "modified" exponential integral. Note that this value is a dimensionless quantity.
        /// </summary>
        /// <param name="tPrev">Integral parameter tPrev.</param>
        /// <param name="dt">Integral parameter dt.</param>
        /// <param name="useSecondOrder">True if the degree constant "m" is 2; otherwise 1.</param>
        /// <param name="revSpeed">Integral parameter revSpeed.</param>
        /// <returns>The approximated value.</returns>
        /// <remarks>
        /// This calculates the solution 
        /// (1/dt) * int_{0}^{dt} {Exp{revSpeed * v} / [1+ m * (Delta * v)/ (1 + Delta * tPrev)]} * dv
        /// Note that this function output is exact if (revSpeed == 0) or (Delta == 0).
        /// </remarks>
        private double GetExpIntegralA(double tPrev, double dt, bool useSecondOrder, double revSpeed)
        {
            bool   isRevSpeedZero = Math.Abs(revSpeed) < CalcUtils.MinReversionRate;
            bool   isDeltaZero    = Math.Abs(fDelta) < CalcUtils.MinReversionRate;
            double m              = useSecondOrder ? 2.0 : 1.0;

            if (isRevSpeedZero && isDeltaZero)
            {
                return 1.0;
            }
            else if (isRevSpeedZero)
            {
                double ratio = m * (fDelta * dt) / (1.0 + fDelta * tPrev);
                return (1.0 / ratio) * Math.Log(1 + ratio);
            }
            else
            {
                double ratio             = m * (fDelta * dt) / (1.0 + fDelta * tPrev);
                double adjRevSpeed       = revSpeed - ratio;
                double adjRevSpeedDt     = adjRevSpeed * dt;
                bool   isAdjRevSpeedZero = Math.Abs(adjRevSpeed) < CalcUtils.MinReversionRate;

                // Let C = ratio = m * (Delta * dt) / (1.0 + Delta * tPrev)
                // Then we can approximate 1 / (1 + C*v) ~= Exp(-C*v), 
                // and the integral is approximated by
                // 1 / [(gamma - C) * dt] * [Exp((gamma - C) * dt) - 1]
                return isAdjRevSpeedZero ? 1.0 : (Math.Exp(adjRevSpeedDt) - 1.0) / adjRevSpeedDt;
            }
        }
    }
}