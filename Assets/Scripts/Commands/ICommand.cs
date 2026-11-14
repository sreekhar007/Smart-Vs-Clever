namespace CleverVsSmart.Commands
{
    public interface ICommand
    {
        bool Execute();
        void Undo();
    }
}
