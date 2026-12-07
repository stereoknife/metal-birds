using System;
using System.Collections.Generic;
using UnityEngine;
using static Unity.Mathematics.math;

[Serializable]
public class FuelController
{
    [SerializeField, Min(0f)] private float maxOutput; // kg/s, rated system flow
    [SerializeField] private List<FuelTank> listOfTanks = new List<FuelTank>();

    private int _tanksNumber;
    private Transform referenceFrame;

    public int TanksNumber => _tanksNumber;
    public float totalFuel { get; private set; }// kg
    public float MaxOutput { get; private set; }// kg/s, currently available
    public Vector3 FuelCG { get; private set; } // aircraft-local position


    public void Initialize(Transform aircraft)
    {
        referenceFrame = aircraft;
        Update(aircraft.rotation);
    }

    public float CalculateMaxOutput(Quaternion orientation)
    {
        // TODO: model fuel pickup and flow limits as a function of orientation.
        // Until tank geometry is available, use the configured rated flow.
        MaxOutput = totalFuel > 0f ? max(0f, maxOutput) : 0f; // if there is fuel, max between 0 and max output,
                                                                   // otherwise no fuel
        return MaxOutput;
    }

    public void CalculateTotalFuelMass() { 
        //This calculates the total fuel mass 
        //and sets a publicly visible variable with it 
        float _temp = 0f;
        _tanksNumber = 0;
        for (int i = 0; i < listOfTanks.Count; i++ )
            {
                FuelTank tank = listOfTanks[i];
                if (!IsValidTank(tank, i)) continue;

                _temp += max(0f, tank.Mass);
                _tanksNumber++;
        }
        totalFuel = _temp;
    }

    // Predicts fuel CG after consumption without changing the tank masses.
    public Vector3 CalculateCG(float deltaTime, float consumption)
    {
        float consumedMass = CalculateRequestedMass(deltaTime, consumption);
        return EvaluateFuelState(consumedMass, false, out _);
    }

    // Actual fuel withdrawal. Returns the supplied mass in kg.
    public float ConsumeFuel(float deltaTime, float consumption)
    {
        float requestedMass = CalculateRequestedMass(deltaTime, consumption);
        EvaluateFuelState(requestedMass, true, out float consumedMass);

        CalculateTotalFuelMass();
        CalculateMaxOutput(referenceFrame != null ? referenceFrame.rotation : Quaternion.identity);
        FuelCG = CalculateCG(0f, 0f);

        return consumedMass;
    }

    public void Update(Quaternion orientation)
    {
        CalculateTotalFuelMass();
        CalculateMaxOutput(orientation);
        FuelCG = CalculateCG(0f, 0f);
    }

    private float CalculateRequestedMass(float deltaTime, float consumption)
    {
        float suppliedFlow = min(max(0f, consumption), MaxOutput) * max(0f, deltaTime);
        return suppliedFlow;
    }

    // Drain tanks in list order; use each tank transform as its fixed fuel CG.
    // The same calculation serves both CG prediction and actual withdrawal.
    private Vector3 EvaluateFuelState(float requestedMass, bool consume, out float consumedMass)
    {
        float remainingRequest = requestedMass;
        float remainingFuel = 0f;
        Vector3 moment = Vector3.zero;
        consumedMass = 0f;

        for (int i = 0; i < listOfTanks.Count; i++)
        {
            FuelTank tank = listOfTanks[i];
            if (!IsValidTank(tank, i)) continue;

            float mass = max(0f, tank.Mass);
            float withdrawn = min(mass, remainingRequest);
            float remainingMass = mass - withdrawn;

            if (consume && withdrawn > 0f)
                tank.Mass = remainingMass;

            remainingRequest -= withdrawn;
            consumedMass += withdrawn;

            Vector3 position = referenceFrame != null
                ? referenceFrame.InverseTransformPoint(tank.transform.position)
                : tank.transform.position;

            moment += position * remainingMass;
            remainingFuel += remainingMass;
        }

        return remainingFuel > 0f ? moment / remainingFuel : Vector3.zero;
    }

    private bool IsValidTank(FuelTank tank, int index)
    {
        return tank != null && listOfTanks.IndexOf(tank) == index;
    }
}
