// -----------------------------------------------------------------------------
// Name         FactorMarketModel
// Author:      SunGard
// Project:     Market Model for interest rates.
// -----------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing.Design;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// An identifiable Market Model Wiener process. These processes are assumed orthogonal
    /// within a given market model (independent from each other, but not from the driving
    /// processes of other market prices in the simulation.)
    /// </summary>
    [Serializable]
    public class MarketModelProcess : WienerProcess
    {
    }

    /// <summary>
    /// This class represents loadings on all the driving Wiener processes in the model for
    /// a given rate as a function of time to expiry. For instance, in a two factor model
    /// there must be two curves in each instance of this list, and for a rate expiring at T, at
    /// time t the weighted Wiener process is fBeta[0][T-t] x w1[T-t] + fBeta[1][T-t] x w2[T-t].
    /// (Note that the weights must be normalized so that the sum of the squares is 1 in
    /// order to recover the modelled volatility at interpolated times.)
    /// </summary>
    [Serializable]
    public class CurveList : DisplayableList<RateCurve>
    {
        /// <summary>
        /// Deep copy of a CurveList.
        /// </summary>
        public void Assign(CurveList source)
        {
            if (Object.ReferenceEquals(this, source))
                return;

            this.Clear();
            foreach (RateCurve sourceRateCurve in source)
            {
                var rateCurve = new RateCurve();
                rateCurve.Assign(sourceRateCurve);
                this.Add(rateCurve);
            }
        }
    }

    /// <summary>
    /// One in a set of Libor rates encompassed by a Libor market model.
    /// </summary>
    [Serializable]
    public class LiborRate : PresentableObject, IStringConverter, IComparable<LiborRate>
    {
        /// <summary>
        /// The instantaneous rate volatility function. Note that this curve is required
        /// to end at expiry (reset) of the rate.
        /// </summary>
        protected RateCurve fVolatility = new RateCurve();

        public RateCurve Volatility
        {
            get { return fVolatility; } set { fVolatility.Assign(value); }
        }

        public void FromString(string value)
        {
            Property.SetPropPacked(this, value);
        }

        public override string ToString()
        {
            return Property.GetPropPacked(this);
        }

        public int CompareTo(LiborRate other)
        {
            double thisReset  = GetReset();
            double otherReset = other.GetReset();
            return thisReset.CompareTo(otherReset);
        }

        public bool Equals(LiborRate other)
        {
            return GetReset() == other.GetReset();
        }

        /// <summary>
        /// Return the expiry (reset date) of the Libor rate.
        /// </summary>
        public double GetReset()
        {
            return fVolatility.LastX();
        }

        /// <summary>
        /// Calculate the average volatility over the interval [t,T].
        /// </summary>
        /// <param name="t">Start of averaging interval</param>
        /// <param name="T">End of averaging interval</param>
        /// <returns></returns>
        public double AverageVolatility(double t, double T)
        {
            // approximate with the simple average of the endpoints; this will only
            // span multiple points in the case of the variance calculation in GetValue(),
            // where it makes negligible difference
            return 0.5 * (fVolatility[t] + fVolatility[T]);
        }

        /// <summary>
        /// Deep copy of a LiborRateList.
        /// </summary>
        public void Assign(LiborRate source)
        {
            if (Object.ReferenceEquals(this, source))
                return;

            fVolatility.Assign(source.Volatility);
        }
    }

    /// <summary>
    /// List of all rates encompassed by a given model.
    /// </summary>
    [Serializable]
    public class LiborRateList : DisplayableList<LiborRate>
    {
        /// <summary>
        /// Deserialization of list also automatically sorts the rates.
        /// </summary>
        /// <param name="value">String representation of contract list</param>
        public override void FromString(string value)
        {
            base.FromString(value);
            Sort();
        }

        /// <summary>
        /// Checks the validity and consistency of the rate entries in the list.
        /// </summary>
        public void Validate(ErrorList errors, FactorID ID)
        {
            if (Count < 1)
                errors.Add(ErrorLevel.Error, "List of rates is empty for market model " + ID.ToString());

            for (int i = 1; i < Count; ++i)
            {
                if (this[i].CompareTo(this[i - 1]) <= 0)
                {
                    errors.Add(ErrorLevel.Error, "Libor rates must be in ascending order of expiry for market model " + ID.ToString());
                    break;
                }
            }
        }

        /// <summary>
        /// Deep copy of a LiborRateList.
        /// </summary>
        public void Assign(LiborRateList source)
        {
            if (Object.ReferenceEquals(this, source))
                return;

            this.Clear();
            foreach (LiborRate sourceLiborRate in source)
            {
                var liborRate = new LiborRate();
                liborRate.Assign(sourceLiborRate);
                this.Add(liborRate);
            }
        }
    }

    /// <summary>
    /// Naive (i.e. very slow) implementation of the Libor Market Model as described in
    /// "Modern Pricing of Interest-Rate Derivatives" by Riccardo Rebonato. This
    /// implementation is intended for validation only.
    /// </summary>
    [Serializable]
    public class MarketInterestRateModel : InterestRateModel, IMarketModelParameters, ICorrelatedNormalCoefficients
    {
        public const string FwdRateName = "FwdIntRate";

        protected LiborRateList fRates = new LiborRateList();
        protected CurveList fBetas = new CurveList();
        protected Period fLastTenor = 0;
        [NonSerialized]
        protected MarketModelProcess[] fProcesses = null;
        [NonSerialized]
        protected RateVectorCurve[] fFwdRates = null;
        [NonSerialized]
        protected DoubleArray fResets = null;
        [NonSerialized]
        protected DoubleArray fTenors = null;
        [NonSerialized]
        protected List<double> fTimeGrid = null;
        [NonSerialized]
        protected RateCurve fNormalizer = null;

        public Period Last_Tenor
        {
            get { return fLastTenor; } set { fLastTenor = value; }
        }

        public LiborRateList Rates
        {
            get { return fRates;     } set { fRates.Assign(value); }
        }

        public CurveList Betas
        {
            get { return fBetas;     } set { fBetas.Assign(value); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (MarketInterestRateModel)to;

            // Properties
            obj.Last_Tenor = this.Last_Tenor;
            obj.Rates = this.Rates;
            obj.Betas = this.Betas;

            // Fields
        }

        /// <summary>
        /// Returns the dimension of the Wiener process associated with this model.
        /// </summary>
        public int GetDimension()
        {
            return Betas.Count;
        }

        /// <summary>
        /// Gets the tenor of the rate corresponding to the given index.
        /// </summary>
        /// <param name="index">Zero-based position of the rate in the list</param>
        /// <returns>The tenor in years</returns>
        public double GetTenor(int index)
        {
            if (index < Rates.Count - 1)
                return Rates[index + 1].GetReset() - Rates[index].GetReset();
            else if (index == Rates.Count - 1)
                return Last_Tenor;
            else
                throw new AnalyticsException("Tenor requested for rate - index " + index.ToString() + " out of bounds");
        }

        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            fRates.Validate(errors, fID);

            if (Last_Tenor == 0.0)
                errors.Add(ErrorLevel.Error, "Last Libor rate tenor must be greater than zero for market model " + fID.ToString());
        }

        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            int dimension = GetDimension();
            if (dimension < 1)
                return;
            fProcesses = new MarketModelProcess[dimension];
            for (int i = 0; i < dimension; i++)
            {
                fProcesses[i] = riskFactors.Register<MarketModelProcess>(new string[] { fID.ToString(), "LMM" + Convert.ToString(i + 1) });
            }
        }

        /// <summary>
        /// Calculate the simulated evolution of each rate under the current scenario.
        /// </summary>
        public override void Prepare(PriceFactorList Factors)
        {
            base.Prepare(Factors);

            Initialize(Factors);
            if (fRates.Count < 1)
                return;

            double horizon = CalcUtils.DaysToYears(Factors.EndDate - Factors.BaseDate);

            // evolve according to the precomputed time grid
            double oldT = 0;
            for (int tIdx = 0; tIdx < fTimeGrid.Count; tIdx++)
            {
                double t = fTimeGrid[tIdx];
                if (t <= 0)
                    continue;

                // find the next rate that expires after oldT; by construction of the timegrid,
                // it does not expire before t
                int nIdx = NextResetIndex(oldT);
                if (nIdx < 0)
                    break;

                double dT = t - oldT;

                // evolve each rate that expires after oldT in the spot measure
                for (int rIdx = nIdx; rIdx < fResets.Count && fResets[rIdx] <= horizon; rIdx++)
                {
                    LiborRate rateR   = fRates[rIdx - 1];    // index one less than forward rate
                    double    volR    = rateR.AverageVolatility(oldT, t);
                    double    dtR     = fResets[rIdx] - oldT;
                    double    normalR = fNormalizer[dtR];

                    // "freeze" the drift at oldT, i.e. assume constant from oldT to t with
                    // the value at oldT and calculate each rate at t conditioned on the
                    // realized rate values at oldT
                    using (var cache = Vector.Cache(Factors.NumScenarios))
                    {
                        Vector drift = cache.GetClear();
                        for (int i = nIdx; i <= rIdx; i++)
                        {
                            LiborRate rateI = fRates[i - 1];    // index one less than forward rate
                            double volI = rateI.AverageVolatility(oldT, t);
                            double rhoRI = 0;
                            double dtI = fResets[i] - oldT;
                            double normalI = fNormalizer[dtI];

                            for (int j = 0; j < GetDimension(); j++)
                            {
                                rhoRI += normalR * Betas[j][dtR] * normalI * Betas[j][dtI];
                            }
                            using (var cache2 = Vector.Cache(Factors.NumScenarios))
                            {
                                Vector interest = cache2.Get(fFwdRates[i][oldT] * fTenors[i]);
                                drift.AddProduct(volI * rhoRI, interest / (1 + interest));
                            }
                        }
                        drift.MultiplyBy(volR);

                        Vector dZ = cache.GetClear();
                        Vector current = cache.Get();
                        Vector old = cache.Get();

                        for (int j = 0; j < GetDimension(); j++)
                        {
                            VectorCurve path = fProcesses[j].Path();
                            path.GetValue(current, t);
                            path.GetValue(old, oldT);
                            dZ.AddProduct(normalR * Betas[j][dtR], current - old);
                        }

                        fFwdRates[rIdx].SetValue(t, fFwdRates[rIdx][oldT] * (1 + drift * dT + volR * dZ));
                    }
                }

                oldT = t;
            }
        }

        /// <summary>
        /// Return the discount factor from u back to t as of time t.
        /// </summary>
        public override void GetValue(Vector vout, double t, double u)
        {
            if (t <= 0)
            {
                vout.Assign(VectorMath.Exp(-fPriceFactor.GetVectorCurve()[u] * u));
                return;
            }

            if (fResets == null || fResets.Count < 1 || t > fResets[fResets.Count - 1] || u > fResets[fResets.Count - 1])
            {
                vout.Clear();
                return;
            }

            // Discount factors are only modelled on reset dates. When either t or u
            // falls between reset dates, we must use some form of interpolation. Here
            // we use a scheme described by Erik Schloegl in his paper "Arbitrage-free
            // Interpolation in Models of Market Observable Interest Rates". Unlike most
            // arbitrage-free schemes, this one assigns positive volatilities to short
            // bond prices by interpolating between the previous and next market rates.
            vout.Assign(1.0);
            if (t >= u)
                return;

            using (var cache = Vector.CacheLike(vout))
            {
                // Discount from Next(t) back to t, using a rate interpolated linearly
                // between the rate that reset before t and the next rate that resets after t.
                int tIdx = PreviousResetIndex(t);
                int nIdx = tIdx + 1;
                double tenor = fResets[nIdx] - t;
                double alpha = tenor / fTenors[tIdx];
                Vector rate = cache.Get(alpha * fFwdRates[tIdx][t] + (1 - alpha) * fFwdRates[nIdx][t]);
                vout.Assign(vout / (1 + rate * tenor));

                // Now discount from Next(u) back to Next(t) using the modelled rates
                int uIdx = PreviousResetIndex(u);
                for (int i = nIdx; i <= uIdx; i++)
                {
                    vout.Assign(vout / (1 + fFwdRates[i][t] * fTenors[i]));
                }

                // Finally, future value from u to Next(u) using a rate interpolated linearly
                // between the rate that reset before u and the next rate that resets after u.
                // In this case, we must apply a small correction factor to change the expectation
                // of the rate reseting at Next(u) from the spot to the T-Next(u)+1 forward measure.
                if (fResets[uIdx] == u)
                {
                    // avoid attempting to index the next rate if unnecessary
                    vout.Assign(vout * (1 + fFwdRates[uIdx][t] * fTenors[uIdx]));
                }
                else
                {
                    nIdx = uIdx + 1;
                    tenor = fResets[nIdx] - u;
                    alpha = tenor / fTenors[uIdx];

                    LiborRate rateN = fRates[nIdx - 1];

                    // Approximate the volatilty integral with the average - the correction
                    // is usually negligible
                    double variance = rateN.AverageVolatility(t, u);
                    variance *= variance * (u - t);

                    Vector forwardRateN = cache.Get(fFwdRates[nIdx][t]);
                    Vector correction = cache.Get(1 + fTenors[nIdx] * forwardRateN * (Math.Exp(variance) - 1) / (1 + fTenors[nIdx] * forwardRateN));

                    rate.Assign(alpha * fFwdRates[uIdx][t] + (1 - alpha) * forwardRateN * correction);
                    vout.Assign(vout * (1 + rate * tenor));
                }
            }
            return;
        }

        /// <summary>
        /// Deflate from time t back to time u using realized interest rates. In the case
        /// of the market model, the numeraire is the money market account compounded
        /// discretely on the model rate reset dates.
        /// </summary>
        /// <param name="vout">Deflation factor.</param>
        /// <param name="t">Time of the cashflow to deflate</param>
        /// <param name="u">Historically realized time to deflate to</param>
        public override void GetDeflator(Vector vout, double t, double u)
        {
            TimeGridDeflation(vout, t, u, fResets);
        }

        /// <summary>
        /// ICorrelatedNormalCoefficients implementation.
        /// For each correlated normal in modelCorrelatedNormals, adds a row to coefficientMatrix giving the
        /// coeeficients of that correlated normal with respect the factors in the statistics set.
        /// </summary>
        public virtual void CalculateCoefficients(IStatistics statistics, Type priceFactorType, RiskFactorList modelCorrelatedNormals, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            if (modelCorrelatedNormalIndexes.Count != GetDimension())
                throw new CalibrationException(string.Format("Incorrect number of correlated normals for {0}.", GetKey()));

            // Get indexes of forward interest rates in statistics set
            List<int> indexes;
            List<string> points;
            statistics.FindEntries(FwdRateName, fID, out indexes, out points);
            if (indexes.Count == 0)
                return; // No statistics for forward rates

            ForwardRateDictionary forwardRates = new ForwardRateDictionary();
            forwardRates.SetEntries(indexes, points);
            int[] modelIndexes = new int[Rates.Count];
            for (int i = 0; i < modelIndexes.Length; i++)
            {
                modelIndexes[i] = forwardRates.GetIndex(Rates[i].GetReset(), GetTenor(i));
            }

            int primaryRow = -1;
            for (int c = 0; c < GetDimension(); ++c)
            {
                if (primaryRow < 0)
                    primaryRow = modelCorrelatedNormalIndexes[c];

                // Get eigenvector for this PC factor
                RateCurve eigenvector = Betas[c];

                // Set the coefficients for this PC factor
                CoefficientRow row = new CoefficientRow(primaryRow);
                coefficientMatrix[modelCorrelatedNormalIndexes[c]] = row;
                for (int i = 0; i < Rates.Count; ++i)
                {
                    // Set the coefficent for this PC factor and interest rate term.
                    // The generic normalisation will later divide this coefficient by the PC factor's eigenvalue
                    row[modelIndexes[i]] = eigenvector.Y[i];
                }
            }
        }

        /// <summary>
        /// Allocate quasi-persistent arrays to prevent undue heap exercise.
        /// </summary>
        protected void Initialize(PriceFactorList factors)
        {
            const double MinRate = 0.0001;

            if (fRates.Count < 1)
                return;

            // there is one forward rate for each rate input to the model, plus a spot rate
            // up to the first reset
            int nRates = fRates.Count + 1;
            fFwdRates = new RateVectorCurve[nRates];
            fResets = new DoubleArray(nRates, nRates);
            fTenors = new DoubleArray(nRates, nRates);

            // time zero rates are implied forwards; each rate is assumed to expire at
            // the end of its variance curve and have tenor up to the next expiry, except
            // for the last rate whose tenor is specified explicitly
            double t1 = 0;
            double t2 = fRates[0].GetReset();
            var curve = fPriceFactor.GetVectorCurve();
            fResets[0] = 0.0;
            fFwdRates[0] = new RateVectorCurve(factors.NumScenarios, VectorType.Float);
            fFwdRates[0].SetValue(0, (VectorMath.Exp(curve[t2] * t2) - 1) / t2);
            fTenors[0] = t2;
            for (int i = 1; i < fFwdRates.Length - 1; i++)
            {
                t1 = t2;
                t2 = fRates[i].GetReset();
                fResets[i] = t1;
                fTenors[i] = t2 - t1;
                fFwdRates[i] = new RateVectorCurve(factors.NumScenarios, VectorType.Float);
                fFwdRates[i].SetValue(0, (VectorMath.Exp(curve[t2] * t2 - curve[t1] * t1) - 1) / fTenors[i]);
            }
            t1 = t2;
            t2 = t1 + fLastTenor;
            fResets[fFwdRates.Length - 1] = t1;
            fTenors[fFwdRates.Length - 1] = t2 - t1;
            fFwdRates[fFwdRates.Length - 1] = new RateVectorCurve(factors.NumScenarios, VectorType.Float);
            fFwdRates[fFwdRates.Length - 1].SetValue(0, (VectorMath.Exp(curve[t2] * t2 - curve[t1] * t1) - 1) / fTenors[fFwdRates.Length - 1]);

            // enforce positive initial rates
            foreach (RateVectorCurve crv in fFwdRates)
            {
                crv.SetValue(0.0, VectorMath.Max(crv[0.0], MinRate));
            }

            // the timegrid on which to evolve dates is the union of the model timegrid and
            // the simulation scenario timegrid; the horizon of evolution is determined by
            // the scenario timegrid
            fTimeGrid = new List<double>(fResets.Count);

            VectorCurve path0 = fProcesses[0].Path();
            // start with the simulation grid dates - infer them from the first risk factor
            for (int i = 1; i < path0.Count; i++)
                fTimeGrid.Add(path0.X[i]);

            double horizon = Math.Min(CalcUtils.DaysToYears(factors.EndDate - factors.BaseDate), path0.LastX());

            // make sure that that we don't jump over any reset dates
            for (int i = 1; (i < fResets.Count) && (fResets[i] <= horizon); i++)
                fTimeGrid.Add(fResets[i]);

            // sort and remove duplicates
            fTimeGrid.Sort();
            if (fTimeGrid.Count > 0)
            {
                List<double> aList = new List<double>(fTimeGrid.Count);
                aList.Add(fTimeGrid[0]);
                for (int i = 1; i < fTimeGrid.Count; i++)
                {
                    if (fTimeGrid[i] > fTimeGrid[i - 1])
                        aList.Add(fTimeGrid[i]);
                }

                fTimeGrid.Clear();
                fTimeGrid.AddRange(aList);
            }

            // The betas will already be normalized at the points where they are specified,
            // but need to be normalized at points where they are interpolated
            fNormalizer = new RateCurve();
            for (int tIdx = 0; tIdx < fTimeGrid.Count - 1; tIdx++)
            {
                for (int rIdx = fResets.Count - 1; rIdx > 0 && fResets[rIdx] > fTimeGrid[tIdx]; rIdx--)
                {
                    double dT = fResets[rIdx] - fTimeGrid[tIdx];
                    double K = 0;
                    for (int i = 0; i < GetDimension(); i++)
                        K += fBetas[i][dT] * fBetas[i][dT];

                    fNormalizer[dT] = Math.Sqrt(1 / K);
                }
            }
        }

        /// <summary>
        /// Return the largest index such that fResets[index] <= t.
        /// </summary>
        protected int PreviousResetIndex(double t)
        {
            return fResets.Locate(t);
        }

        /// <summary>
        /// Return the smallest index such that t < fResets[index].
        /// </summary>
        protected int NextResetIndex(double t)
        {
            int index = PreviousResetIndex(t) + 1;
            if (index >= fResets.Count)
                index = -1;
            return index;
        }
    }
}