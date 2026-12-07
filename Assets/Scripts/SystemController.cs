using UnityEngine;


public class SystemController : MonoBehaviour
{
    [SerializeField] private ElectricsController electrics = new ElectricsController();
    [SerializeField] private FuelController fuel = new FuelController();

    // Unity cannot serialize a list of interface references directly.
    // Assign components implementing IElectricalConsumer in priority order.
    [SerializeField] private MonoBehaviour[] electricalConsumers = new MonoBehaviour[0];

    public ElectricsController Electrics => electrics;
    public FuelController Fuel => fuel;

    private bool initialized;

    private void OnEnable()
    {
        electrics.SubscribeEvents();
    }

    private void OnDisable()
    {
        electrics.UnsubscribeEvents();
        if (initialized) electrics.Shutdown();
    }

    private void Start()
    {
        fuel.Initialize(transform);

        foreach (MonoBehaviour component in electricalConsumers)
        {
            if (component == null) continue;

            if (component is IElectricalConsumer consumer)
                electrics.RegisterConsumer(consumer);
            else
                Debug.LogWarning($"{component.name} does not implement IElectricalConsumer.", component);
        }

        electrics.Initialize(fuel);
        initialized = true;
    }

    private void Update()
    {
        // Refresh fuel availability before the electrical system requests fuel.
        fuel.Update(transform.rotation);
        electrics.UpdateElectricalSystem(Time.deltaTime);
    }
}
